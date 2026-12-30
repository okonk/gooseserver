# Deploying Goose on Debian 12 with Docker

This guide deploys the server on a fresh Debian 12 VPS using Docker. The image is
read-only; all mutable state — the SQLite database, `Logs/`, and your
`GooseSettings.json` — lives on a persistent Docker volume mounted at `/data`
(the server's `--datadir`).

## 1. Install Docker

```sh
sudo apt-get update
sudo apt-get install -y ca-certificates curl
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/debian/gpg -o /etc/apt/keyrings/docker.asc
sudo chmod a+r /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/debian $(. /etc/os-release && echo "$VERSION_CODENAME") stable" \
  | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null
sudo apt-get update
sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
```

Add your user to the `docker` group (then log out and back in, or use `sudo` for
the remaining commands):

```sh
sudo usermod -aG docker $USER
```

## 2. Get the code

```sh
git clone git@github.com:okonk/gooseserver.git
cd gooseserver
```

## 3. Configure before the first run

Edit `GooseSettings.json` and make sure `ServerType`, `DatabaseName`, `DataLinkId`
and `DataPath` match the game you're running. The file in the repo is currently
inconsistent (`ServerType: Illutia` but `DatabaseName: AsperetaGoose` with the
Aspereta sheet ID) — fix it now, because the first start imports whatever sheet is
configured into the database.

The first start also seeds a copy of this file into the data volume
(`/data/GooseSettings.json`). From then on that copy is authoritative — to change
settings later, edit it (see step 7) rather than the repo copy.

## 4. Build and start

```sh
docker compose up -d --build
```

First build downloads the .NET 11 SDK/runtime images and NuGet packages, so give
it a few minutes. Watch the first start:

```sh
docker compose logs -f goose
```

You should see it create the schema, import the Google Sheet, load the game, and
finish with `Finished loading game. Ready to join.` The server listens on TCP
**2006**.

## 5. Firewall

Open the game port (adjust to your provider's firewall if you use one):

```sh
sudo ufw allow 2006/tcp
```

Configure your client to connect to the VPS IP on port 2006.

## 6. Making a character a GM

Do this with the server **stopped**. The running server holds the authoritative
copy of every player in memory and periodically writes it back to the database,
so a direct DB edit while it runs gets overwritten on the next player save — and
wouldn't take effect until a restart anyway.

```sh
docker compose stop
docker compose run --rm --entrypoint sqlite3 goose /data/AsperetaGoose.db \
  "UPDATE players SET access_status=9 WHERE player_name='namegoeshere';"
docker compose start
```

(The DB filename comes from `DatabaseName` in `GooseSettings.json`;
`access_status=9` is GameMaster.)

## 7. Editing settings / data dir layout

Everything persistent lives in the `gooseserver_goose-data` volume:

| Path in container | Purpose |
|---|---|
| `/data/GooseSettings.json` | settings (seeded from the image on first start) |
| `/data/<DatabaseName>.db` (+ `-wal`/`-shm`) | the game database |
| `/data/Logs/` | server logs; `casts-*.log` are `/castwatch` logs (casts, steps and swings), deleted after 14 days |
| `/data/GooseData.sql` | last `updatesql` export (when run) |
| `/data/crashlog.txt` | last crash stack trace (when present) |

To inspect or edit the volume from the host:

```sh
docker run --rm -it -v gooseserver_goose-data:/data alpine sh
```

To pull a file out:

```sh
docker run --rm -v gooseserver_goose-data:/data -v "$PWD":/out alpine \
  cp /data/GooseSettings.json /out/
```

## 8. Updating the server

```sh
git pull
docker compose up -d --build
```

The volume is untouched, so players, settings, and logs survive.

### Schema upgrades (one-time, per release)

Some releases add columns to existing tables. The server does **not** migrate an
existing database automatically, so apply the statements below once, with the
server stopped, before starting the new binary. Make a backup first (see section
9), then:

```sh
docker compose stop
docker compose run --rm --entrypoint sqlite3 goose /data/AsperetaGoose.db \
  "ALTER TABLE quest_requirements ADD script_path TEXT DEFAULT '' NOT NULL;
   ALTER TABLE quest_requirements ADD script_params TEXT DEFAULT '' NOT NULL;
   ALTER TABLE quest_rewards ADD script_path TEXT DEFAULT '' NOT NULL;
   ALTER TABLE quest_rewards ADD script_params TEXT DEFAULT '' NOT NULL;"
docker compose start
```

`/data/AsperetaGoose.db` is the file named by `DatabaseName` in
`GooseSettings.json` — substitute if yours differs. If you skip this step, the new
server cannot load quests ("no such column: script_path").

To re-import game
data from the sheet, stop the server first (the running server holds the DB
exclusively), then run `updatesql` — it imports and exits on its own — and start
again:

```sh
docker compose stop
docker compose run --rm goose dotnet Goose.dll updatesql
docker compose start
```

(or use the in-game GM command `/updatesql` for a live update).

## 9. Backups

Stop the container first — SQLite runs in WAL mode and copying only the `.db`
while `-wal` has uncheckpointed data produces an incomplete backup:

```sh
docker compose stop
docker run --rm -v gooseserver_goose-data:/data -v "$PWD":/backup alpine \
  tar czf /backup/goose-backup-$(date +%F).tgz -C /data .
docker compose start
```

## 10. Custom scripts

By default `Data/` (maps, `.csx` scripts) ships in the image and updates with
`git pull` + rebuild. If you want operator-owned scripts that survive rebuilds,
copy the scripts out once and bind-mount them (see the commented volume in
`docker-compose.yml`):

```sh
mkdir -p server-scripts
docker compose cp goose:/app/Data/Illutia/Scripts/. server-scripts/
```

then uncomment the `./server-scripts:/app/Data/Illutia/Scripts` volume in
`docker-compose.yml` and `docker compose up -d`. Note this replaces the image's
scripts wholesale (including `CrystalCritterSpawner.csx`).

## 11. Running a staging server alongside production

Use a separate checkout so staging can track a different branch without touching
what production builds:

```sh
git clone git@github.com:okonk/gooseserver.git ~/gooseserver-staging
cd ~/gooseserver-staging
cat > .env <<'ENV'
COMPOSE_PROJECT_NAME=gooseserver-staging
GOOSE_TAG=staging
GOOSE_CONTAINER=goose-staging
GOOSE_PORT=2007
ENV
docker compose up -d --build
```

The `.env` must exist before the first `docker compose` command. Without it the
checkout uses production's project name, image tag and container, and
`docker compose up` would replace the production container.

Staging gets its own volume (`gooseserver-staging_goose-data`) and imports a
fresh database from the sheet on first start. Inside the container it still
listens on 2006; only the host port differs. Connect the client to port 2007.

To seed staging with a copy of production data instead, do this before the
first staging start:

```sh
docker compose -p gooseserver stop
docker volume create gooseserver-staging_goose-data
docker run --rm -v gooseserver_goose-data:/from -v gooseserver-staging_goose-data:/to \
  alpine cp -a /from/. /to/
docker compose -p gooseserver start
```

Docker-published ports usually bypass `ufw`. To keep staging private, set
`GOOSE_PORT=127.0.0.1:2007` and reach it over an SSH tunnel.

## Troubleshooting

* **Import fails on first start** — the container needs outbound HTTPS to
  Google Sheets; check `DataLinkId` and that the sheet is shared publicly.
* **Port not reachable** — the server binds `0.0.0.0:2006`; check the host
  firewall (`ufw status`) and your provider's security group.
* **Container exits immediately** — `docker compose logs goose` shows the
  reason; a bad `GooseSettings.json` aborts at startup.
