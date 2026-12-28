using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Goose
{
    public static class P
    {
        private static int ExtraStatPercent(double value) =>
            (int)Math.Round(Utils.ExactProduct(value, 10000), MidpointRounding.AwayFromZero);

        // Order is append-only and mirrored by the client (Goose2ClientGodot ItemStats.cs /
        // ItemTooltipText.Build): haste, spellDamage, spellCrit, meleeDamage, meleeCrit,
        // damageReduction, hpPercentRegen, hpStaticRegen, mpPercentRegen, mpStaticRegen,
        // spPercentRegen, spStaticRegen.
        private static string ExtraStatsPayload(AttributeSet stats)
        {
            int[] values =
            [
                ExtraStatPercent(stats.Haste),
                ExtraStatPercent(stats.SpellDamage),
                ExtraStatPercent(stats.SpellCrit),
                ExtraStatPercent(stats.MeleeDamage),
                ExtraStatPercent(stats.MeleeCrit),
                ExtraStatPercent(stats.DamageReduction),
                ExtraStatPercent(stats.HPPercentRegen),
                stats.HPStaticRegen,
                ExtraStatPercent(stats.MPPercentRegen),
                stats.MPStaticRegen,
                ExtraStatPercent(stats.SPPercentRegen),
                stats.SPStaticRegen,
            ];

            int last = Array.FindLastIndex(values, value => value != 0);
            return last < 0 ? "" : string.Join(",", values.AsSpan(0, last + 1).ToArray());
        }

        public static Func<string, string> LoginAccepted = (message) => { return "LOK" + message; };
        public static Func<string, string> LoginDenied = (message) => { return "LNO" + message; };
        public static Func<string, string> ServerMessage = (message) => { return "$7" + message; };
        public static Func<string, string> GroupMessage = (message) => { return "$3" + message; };
        public static Func<string, string> GuildMessage = (message) => { return "$2" + message; };
        public static Func<string, string> TellMessage = (message) => { return "$6" + message; };
        public static Func<NoticeType, string, string> Notice = (type, message) => { return "NTF" + (int)type + "," + message; };

        // The 0 in here is for AFK, but I don't see the use of it
        public static Func<Player, string, string> Tell = (player, message) => { return $"&{player.Name},0,{message}"; };

        // TODO: What is the hash? -- White/normal text
        public static Func<string, string> HashMessage = (message) => { return "#" + message; };
        public static Func<int, int, int, string> SpellPlayer = (loginId, animationId, animationFile) => { return "SPP" + loginId + "," + animationId + "," + animationFile; };
        public static Func<int, int, int, int, string> SpellTile = (x, y, animationId, animationFile) =>
        {
            return "SPA" +
                x + "," +
                y + "," +
                animationId + "," +
                animationFile;
        };

        public static Func<GroundZone, long, string> ZoneAdd = (zone, remainingMs) =>
            "ZADD" + zone.Id + "," + zone.Effect.Animation + "," + zone.Effect.AnimationFile + "," +
            zone.Effect.ZoneStyle + "," + remainingMs + "," +
            string.Join(",", zone.Tiles.OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => t.X + "," + t.Y));

        public static Func<int, string> ZoneDelete = (id) => "ZDEL" + id;

        public static Func<Player, string> ExpBar = (player) =>
        {
            if (player.Class.GetLevel(player.Level) is null) return "TNL0,0,0," + player.ExperienceSold;

            long percent, tnl, exp;
            if (player.Class.GetLevel(player.Level)!.Experience == 0)
            {
                percent = 100;
                tnl = exp = player.Experience;
            }
            else
            {
                long prev;
                if (player.Level == 1) prev = 0;
                else prev = player.Class.GetLevel(player.Level - 1)!.Experience;

                long next = player.Class.GetLevel(player.Level)!.Experience;
                tnl = next - player.Experience;
                exp = player.Experience;
                percent = (long)(((float)(exp - prev) / (next - prev)) * 100);
            }

            return "TNL" + Math.Min(100, percent) + "," + exp + "," + tnl + "," + player.ExperienceSold;
        };

        public static Func<int, string> EraseCharacter = (loginId) => { return "ERC" + loginId; };
        public static Func<int, string, string, string> Chat = (loginId, name, message) => { return "^" + loginId + "," + name + ": " + message; };
        public static Func<string> DoneSendingMap = () => { return "DSM"; };
        public static Func<int, string> SetYourCharacter = (loginId) => { return "SUC" + loginId; };
        public static Func<Player, string> SetYourPosition = (player) => { return "SUP" + player.MapX + "," + player.MapY; };
        // TODO: No clue what "AMA" stands for. AdminModeActivate?
        public static Func<int, string> AdminMode = (loginId) => { return "AMA" + loginId + ",1"; };
        public static Func<ICharacter, int, int, string> CharacterIcon = (character, sheet, graphic) =>
            { return "CHI" + character.LoginID + "," + sheet + "," + graphic; };

        /**
         * MKCString, returns the MKC packet string for this character
         *
         * MKCid,character type,name,title,surname,guild,x,y,facing,hp percent,body,
         * body pose,hair id,chest id,chest r,g,b,a,helm id,helm r,g,b,a,
         * pants id,pants r,g,b,a,shoes id,shoes r,g,b,a,
         * shield id,shield r,g,b,a,weapon id,weapon r,g,b,a,hair_r,hair_g,hair_b,hair_a,invis,hide_name,head,respawn_seconds
         *
         * character type = 1 for player, 2 for regular npc, some others for banker and vendors will find later
         * hair id = 20ish for the normal hairs
         * head = 70-73 for faces
         * body pose/state = 1 for normal, 3 for staff, 4 for sword
         * body = values 100-166 are illusions, 1 is male, 11 is female. 2/12 are naga. 3 is skeleton
         * invis = 1 while the character currently has an Invisible buff (IsInvisible)
         * hide_name = 1 for NPCs with the hide_name flag set (HideName), always 0 for players/pets
         * respawn_seconds = seconds until a dead player respawns, 0 while alive (players only)
         *
         * For item r,g,b,a of 0,0,0,0 you can use * instead
         *
         */
        public static Func<Player, string> MakeCharacter = (player) =>
        {
            // Hack to get around the fact pets are a subclass of Player
            if (player is Pet) return MakePetCharacter!((Pet)player);

            int pose = player.BodyState;
            ItemSlot? weapon = player.Inventory.GetEquippedSlot(Inventory.EquipSlots.Weapon);
            if (weapon is not null)
            {
                pose = weapon.Item.BodyState;
            }

            int body = player.IsDead ? player.BodyID : player.CurrentBodyID;

            bool layered = BodyClassification.IsLayered(body);

            return WithAttachments(player, "MKC" + player.LoginID + "," +
                           "1," +
                          player.Name + "," +
                          player.Title + "," +
                          player.Surname + "," +
                          "" + "," + // Guild name
                          player.MapX + "," +
                          player.MapY + "," +
                          (int)player.Facing + "," +
                          (int)(((float)player.CurrentHP / player.MaxHP) * 100) + "," + // HP %
                          body + "," +
                          player.BodyR + "," + // Body Color R
                          player.BodyG + "," + // Body Color G
                          player.BodyB + "," + // Body Color B
                          player.BodyA + "," + // Body Color A
                          (layered ? pose : 3) + "," +
                          (layered ? player.Inventory.DisplayedHairID + "," : "") +
                          (layered ? player.Inventory.EquippedDisplay() : "") + // Note: EquippedDisplay() adds it's own , on end
                          (layered ? player.HairR + "," + player.HairG + "," + player.HairB + "," + player.HairA + "," : "") +
                          (player.IsInvisible ? "1" : "0") + "," + // Invisible
                          "0" + "," + // HideName (players/pets never hidden)
                          (layered ? player.FaceID + "," : "") +
                          player.CalculateMoveSpeed() + "," + // Move Speed
                          (player.Access > Player.AccessStatus.Normal ? "1" : "0") + "," + // Is GM
                          (layered ? player.Inventory.MountDisplay() + "," : "") + // Mount
                          player.RespawnSeconds); // Respawn seconds, 0 = alive
        };

        public static Func<Player, string> UpdateCharacter = (player) =>
        {
            if (player is Pet) return UpdatePet!((Pet)player);

            int pose = player.BodyState;
            ItemSlot? weapon = player.Inventory.GetEquippedSlot(Inventory.EquipSlots.Weapon);
            if (weapon is not null)
            {
                pose = weapon.Item.BodyState;
            }

            int body = player.IsDead ? player.BodyID : player.CurrentBodyID;

            bool layered = BodyClassification.IsLayered(body);

            return "CHP" +
                   player.LoginID + "," +
                   body + "," +
                   player.BodyR + "," + // Body Color R
                   player.BodyG + "," + // Body Color G
                   player.BodyB + "," + // Body Color B
                   player.BodyA + "," + // Body Color A
                   (layered ? pose : 3) + "," +
                   (layered ? player.Inventory.DisplayedHairID + "," : "") +
                   (layered ? player.Inventory.EquippedDisplay() : "") + // Note: EquippedDisplay() adds it's own , on end
                   (layered ? player.HairR + "," : "") +
                   (layered ? player.HairG + "," : "") +
                   (layered ? player.HairB + "," : "") +
                   (layered ? player.HairA + "," : "") +
                   (player.IsInvisible ? "1" : "0") + "," + // Invisible
                   (layered ? player.FaceID + "," : "") +
                   player.CalculateMoveSpeed() + "," + // Move Speed
                   (layered ? player.Inventory.MountDisplay() + "," : "") + // Mount
                   player.RespawnSeconds; // Respawn seconds, 0 = alive
        };

        public static Func<NPC, string> UpdateNPC = (npc) =>
        {
            bool layered = BodyClassification.IsLayered(npc.CurrentBodyID);

            return "CHP" +
                   npc.LoginID + "," +
                   npc.CurrentBodyID + "," +
                   npc.BodyR + "," + // Body Color R
                   npc.BodyG + "," + // Body Color G
                   npc.BodyB + "," + // Body Color B
                   npc.BodyA + "," + // Body Color A
                   (layered ? npc.BodyState : 3) + "," +
                   (layered ? npc.HairID + "," : "") +
                   (layered ? npc.EquippedItems + "," : "") +
                   (layered ? npc.HairR + "," : "") +
                   (layered ? npc.HairG + "," : "") +
                   (layered ? npc.HairB + "," : "") +
                   (layered ? npc.HairA + "," : "") +
                   (npc.IsInvisible ? "1" : "0") + "," + // Invisible
                   (layered ? npc.FaceID + "," : "") +
                   "320," + // Move Speed
                   (layered ? "0,0,0,0,0" : ""); // Mount
        };

        public static Func<NPC, string> MakeNPCCharacter = (npc) =>
        {
            bool layered = BodyClassification.IsLayered(npc.CurrentBodyID);

            return WithAttachments(npc, "MKC" + npc.LoginID + "," +
                        (int)npc.NPCType + "," +
                        npc.Name + "," +
                        npc.Title + "," +
                        npc.Surname + "," +
                        "" + "," + // Guild name
                        npc.MapX + "," +
                        npc.MapY + "," +
                        (int)npc.Facing + "," +
                        (int)(((float)npc.CurrentHP / npc.MaxHP) * 100) + "," + // HP %
                        npc.CurrentBodyID + "," +
                        npc.BodyR + "," + // Body Color R
                        npc.BodyG + "," + // Body Color G
                        npc.BodyB + "," + // Body Color B
                        npc.BodyA + "," + // Body Color A
                        (layered ? npc.BodyState : 3) + "," +
                        (layered ? npc.HairID + "," : "") +
                        (layered ? npc.EquippedItems + "," : "") +
                        (layered ? npc.HairR + "," + npc.HairG + "," + npc.HairB + "," + npc.HairA + "," : "") +
                        (npc.IsInvisible ? "1" : "0") + "," + // Invisible
                        (npc.HideName ? "1" : "0") + "," + // HideName
                        (layered ? npc.FaceID + "," : "") +
                        "320," + // Move Speed
                        "0" + "," + // Player Name Color
                        (layered ? "0,0,0,0,0" : "")); // Mount
        };

        // Wire format: LGT<loginId>,<radius>,<intensity‰>,<rgba>,<flicker‰> — radius 0 means no light (client: LightPacket)
        public static Func<ICharacter, string> Light = (c) =>
        {
            var light = c.Lights.Current;
            return "LGT" + c.LoginID + "," +
                (light?.Radius ?? 0) + "," +
                (int)Math.Round((light?.Intensity ?? 0) * 1000) + "," +
                (light?.Color ?? 0).ToString(CultureInfo.InvariantCulture) + "," +
                (int)Math.Round((light?.Flicker ?? 0) * 1000);
        };

        // Wire convention: remainingMs -1 means persistent, 0..n ms otherwise
        public static Func<int, string, long, string> AddCharacterParticle = (loginId, name, remainingMs) =>
            "APC" + loginId + "," + name + "," + remainingMs;

        public static Func<int, string, string> RemoveCharacterParticle = (loginId, name) =>
            "RPC" + loginId + "," + name;

        public static Func<int, int, string, long, string> AddTileParticle = (x, y, name, remainingMs) =>
            "APM" + x + "," + y + "," + name + "," + remainingMs;

        public static Func<int, int, string, string> RemoveTileParticle = (x, y, name) =>
            "RPM" + x + "," + y + "," + name;

        static string WithAttachments(ICharacter c, string makeCharacter)
        {
            long now = Stopwatch.GetTimestamp();
            string packet = c.Lights.Current is null ? makeCharacter : makeCharacter + "\x1" + Light(c);
            foreach ((string name, long expiresAt) in c.Particles.Active(now).OrderBy(e => e.Key, StringComparer.Ordinal))
                packet += "\x1" + AddCharacterParticle(c.LoginID, name, CharacterParticles.ToWireMs(expiresAt, now));
            return packet;
        }

        public static Func<Pet, string> MakePetCharacter = (npc) =>
        {
            bool layered = BodyClassification.IsLayered(npc.CurrentBodyID);

            return WithAttachments(npc, "MKC" + npc.LoginID + "," +
                        "13" + "," +
                        npc.Name + "," +
                        npc.Title + "," +
                        npc.Surname + "," +
                        "" + "," + // Guild name
                        npc.MapX + "," +
                        npc.MapY + "," +
                        (int)npc.Facing + "," +
                        (int)(((float)npc.CurrentHP / npc.MaxHP) * 100) + "," + // HP %
                        npc.CurrentBodyID + "," +
                        npc.BodyR + "," + // Body Color R
                        npc.BodyG + "," + // Body Color G
                        npc.BodyB + "," + // Body Color B
                        npc.BodyA + "," + // Body Color A
                        (layered ? npc.BodyState : 3) + "," +
                        (layered ? npc.HairID + "," : "") +
                        (layered ? npc.EquippedItems + "," : "") +
                        (layered ? npc.HairR + "," + npc.HairG + "," + npc.HairB + "," + npc.HairA + "," : "") +
                        (npc.IsInvisible ? "1" : "0") + "," + // Invisible
                        "0" + "," + // HideName (players/pets never hidden)
                        (layered ? npc.FaceID + "," : "") +
                        "320," + // Move Speed
                        "0" + "," + // Player Name Color
                        (layered ? "0,0,0,0,0" : "")); // Mount
        };

        public static Func<Pet, string> UpdatePet = (pet) =>
        {
            bool layered = BodyClassification.IsLayered(pet.CurrentBodyID);

            return "CHP" +
                   pet.LoginID + "," +
                   pet.CurrentBodyID + "," +
                   pet.BodyR + "," + // Body Color R
                   pet.BodyG + "," + // Body Color G
                   pet.BodyB + "," + // Body Color B
                   pet.BodyA + "," + // Body Color A
                   (layered ? pet.BodyState : 3) + "," +
                   (layered ? pet.HairID + "," : "") +
                   (layered ? pet.EquippedItems + "," : "") +
                   (layered ? pet.HairR + "," : "") +
                   (layered ? pet.HairG + "," : "") +
                   (layered ? pet.HairB + "," : "") +
                   (layered ? pet.HairA + "," : "") +
                   (pet.IsInvisible ? "1" : "0") + "," + // Invisible
                   (layered ? pet.FaceID + "," : "") +
                   "320," + // Move Speed
                   (layered ? "0,0,0,0,0" : ""); // Mount
        };

        public static Func<bool, string> SeeInvisible = (canSee) => "SINVS" + (canSee ? "1" : "0");

        public static Func<Player, string> WeaponSpeed = (player) =>
        {
            int wps = (int)Utils.MultiplyAndTruncate(
                player.WeaponDelay, (1 - Math.Min(0.95, player.MaxStats.Haste)) * 100);

            return "WPS" + wps + ",0,0";
        };

        public static Func<ItemTile, string> MakeObject = (tile) =>
        {
            var item = tile.ItemSlot.Item;
            string rgba = "*";
            if (item.GraphicA != 0)
            {
                rgba = item.GraphicR + "," +
                item.GraphicG + "," +
                item.GraphicB + "," +
                item.GraphicA;
            }

            string titleText = item.HideModifierNames ? "" : item.Title?.Name ?? "";
            string surnameText = item.HideModifierNames ? "" : item.Surname?.Name ?? "";

            return "DOB" +
                   item.GraphicTile + "," +
                   item.GraphicFile + "," +
                   0 + "," + // sound id
                   0 + "," + // sound file
                   tile.X + "," +
                   tile.Y + "," +
                   titleText + "," + // title
                   (item.BaseName ?? "") + "," +
                   surnameText + "," + // surname
                   tile.ItemSlot.Stack + "," +
                   (int)item.Type + "," +
                   item.Flags + "," +
                   (false ? 1 : 0) + "," + // drop animation if 1
                   rgba + "," +
                   (item.Title?.Color ?? "") + "," +
                   (item.Surname?.Color ?? "") + "," +
                   item.EnchantLevel + "," +
                   item.GlowColor;
        };

        public static Func<ItemTile, string> EraseObject = (tile) =>
        {
            return "EOB" + tile.X + "," + tile.Y;
        };

        public static Func<Player, string, string?> Emote = (player, data) =>
        {
            string[] tokens = data.Split(',');
            if (tokens.Length != 2) return null;

            int animId = 0;
            if (!int.TryParse(tokens[0], out animId) || animId < 1080 || animId > 1091) return null;

            int sheetNum = 0;
            if (!int.TryParse(tokens[1], out sheetNum) || sheetNum < 8 || sheetNum > 10) return null;

            return $"EMOT{player.LoginID},{animId},{sheetNum}";
        };

        public static Func<ICharacter, string> BattleTextStunned = (target) =>
        {
            return "BT" + target.LoginID + ",50";
        };

        public static Func<ICharacter, string> BattleTextRooted = (target) =>
        {
            return "BT" + target.LoginID + ",11";
        };

        public static Func<ICharacter, string> BattleTextDodge = (target) =>
        {
            return "BT" + target.LoginID + ",20";
        };

        public static Func<ICharacter, string> BattleTextMiss = (target) =>
        {
            return "BT" + target.LoginID + ",21";
        };

        public static Func<ICharacter, long, string> BattleTextDamage = (target, damage) =>
        {
            return "BT" + target.LoginID + ",1," + (-damage);
        };

        public static Func<ICharacter, long, string> BattleTextHeal = (target, heal) =>
        {
            return "BT" + target.LoginID + ",7,+" + (-heal);
        };

        public static Func<ICharacter, string, string> BattleTextYellow = (target, message) =>
        {
            return "BT" + target.LoginID + ",60," + message;
        };

        public static Func<ICharacter, string> ChangeHeading = (target) =>
        {
            return "CHH" + target.LoginID + "," + (int)target.Facing;
        };

        public static Func<ICharacter, string> MoveCharacter = (target) =>
        {
            return "MOC" + target.LoginID + "," + target.MapX + "," + target.MapY;
        };

        public static Func<ICharacter, string> Attack = (target) =>
        {
            return "ATT" + target.LoginID;
        };

        public static Func<ICharacter, string> Cast = (target) =>
        {
            return "CST" + target.LoginID;
        };

        public static Func<ICharacter, string> NPCAngryEmote = (target) =>
        {
            return "EMOT" + target.LoginID + ",1087,9";
        };

        /**
         * SNFString, send info string
         *
         * SNFguildname,,classname,level,max_hp,max_mp,max_sp,cur_,cur_mp,cur_sp,
         * stat_str,stat_sta,stat_int,stat_dex,ac,res_f,res_w,res_e,res_a,res_s,gold
         */
        public static Func<Player, string> StatusInfo = (player) =>
        {
            return "SNF" +
                   (player.Guild is not null ? player.Guild.Name : "") + "," + // guild name
                   "" + "," + // Not sure
                   player.Class.ClassName + "," +
                   player.Level + "," +
                   player.MaxHP + "," +
                   player.MaxMP + "," +
                   player.MaxSP + "," +
                   player.CurrentHP + "," +
                   player.CurrentMP + "," +
                   player.CurrentSP + "," +
                   player.MaxStats.Strength + "," +
                   player.MaxStats.Stamina + "," +
                   player.MaxStats.Intelligence + "," +
                   player.MaxStats.Dexterity + "," +
                   player.MaxStats.AC + "," +
                   player.MaxStats.FireResist + "," +
                   player.MaxStats.WaterResist + "," +
                   player.MaxStats.EarthResist + "," +
                   player.MaxStats.AirResist + "," +
                   player.MaxStats.SpiritResist + "," +
                   player.Gold;
        };

        public static Func<Map, string> SendCurrentMap = (map) =>
        {
            return "SCM" + map.FileName + ",1," + map.Name + ",0";
        };

        // Wire format: MFL<pvp>,<items>,<cast> — 1 = enabled
        public static Func<Map, string> SendMapFlags = (map) =>
        {
            return "MFL" + (map.CanPVP ? "1" : "0") + "," +
                        (map.CanUseItems ? "1" : "0") + "," +
                        (map.CanCast ? "1" : "0");
        };

        // Wire format: MWP<x>,<y> — 1-based; position only, later fields may be appended (client: MapWarpPacket)
        public static Func<int, int, string> MapWarp = (x, y) => { return "MWP" + x + "," + y; };

        // Wire format: AMB<startAlpha‰>,<endAlpha‰>,<tint>,<fill>,<elapsedMs>,<durationMs>,<weather> — alphas are thousandths, colors 0xRRGGBBAA as decimal (client: MapAmbiencePacket)
        public static Func<int, int, uint, uint, long, long, WeatherType, string> MapAmbience = (startAlpha, endAlpha, tint, fill, elapsedMs, durationMs, weather) =>
            "AMB" + string.Join(',',
                startAlpha.ToString(CultureInfo.InvariantCulture),
                endAlpha.ToString(CultureInfo.InvariantCulture),
                tint.ToString(CultureInfo.InvariantCulture),
                fill.ToString(CultureInfo.InvariantCulture),
                elapsedMs.ToString(CultureInfo.InvariantCulture),
                durationMs.ToString(CultureInfo.InvariantCulture),
                ((int)weather).ToString(CultureInfo.InvariantCulture));

        // Wire format: MLG<group>,<0|1> (client: LightGroupPacket)
        public static Func<string, bool, string> LightGroup = (group, on) => "MLG" + group + "," + (on ? "1" : "0");

        public static Func<Class, string> ClassUpdate = (@class) =>
        {
            return "CUP" + @class.ClassID + "," + @class.ClassName;
        };

        public static Func<ICharacter, string> VitalsPercentage = (target) =>
        {
            return "VPU" + target.LoginID + "," +
                   (int)(((float)target.CurrentHP / target.MaxHP) * 100) + "," +
                   (int)(((float)target.CurrentMP / target.MaxMP) * 100);
        };

        public static Func<int, int, string, string> WindowTextLine = (windowId, lineNo, line) =>
        {
            return $"WNF{windowId},{lineNo},{line}|0|0|0|0|*";
        };

        // Extended WNF: sheet/graphic drive a leading 32x32 icon on the client; the trailing
        // field is "*" (no tint) or r|g|b|a, which tints the icon (a is the blend factor).
        public static Func<int, int, string, int, int, int, int, int, int, string> WindowLine =
            (windowId, lineNo, line, sheet, graphic, r, g, b, a) =>
            {
                var color = a > 0 ? $"{r}|{g}|{b}|{a}" : "*";
                return $"WNF{windowId},{lineNo},{line}|0|0|{sheet}|{graphic}|{color}";
            };

        public static Func<int, string, string> OpeningLine = (windowId, text) =>
        {
            return $"WNL{windowId},{text}";
        };

        // Replaces the WNF for an option-list line: carries the item's full stats (payload as
        // in VendorItemSlot, no vendor in scope); the client renders the line from the item's
        // name and graphic and shows the item tooltip on hover.
        public static Func<int, int, ItemTemplate, GameWorld, string> WindowLineItem =
            (windowId, lineNo, item, world) =>
            {
                return "WLI" + windowId + "," + lineNo + "|" + VendorItemSlot!(item, world, null, lineNo, 1);
            };

        public static Func<Item, GameWorld, int, long, string> ItemSlot = (item, world, slotId, stack) =>
        {
            var spellEffect = item.SpellEffect;
            int spellEffectChance = (int)item.SpellEffectChance;
            if (item.LearnSpellID != 0)
            {
                var spell = world.SpellHandler.GetSpell(item.LearnSpellID);
                spellEffect = spell?.SpellEffect;
                spellEffectChance = 100;
            }

            string titleText = item.HideModifierNames ? "" : item.Title?.Name ?? "";
            string surnameText = item.HideModifierNames ? "" : item.Surname?.Name ?? "";

            return slotId + "|" +
                    item.GraphicTile + "|" +
                    item.GraphicFile + "|" +
                    titleText + "|" + // title
                    (item.BaseName ?? "") + "|" +
                    surnameText + "|" + //surname
                    stack + "|" +
                    item.Value + "|" +
                    item.Flags + "|" +
                    item.Description + "|" +
                    item.TotalWeaponDamage + "|" +
                    item.TotalWeaponDamage + "|" +
                    (item.TotalWeaponDamage > 0 ? item.WeaponDelay : 0) + "|" +
                    (int)item.Type + "|" +
                    item.TotalStats.AC + "|" +
                    item.TotalStats.HP + "|" +
                    item.TotalStats.MP + "|" +
                    item.TotalStats.SP + "|" +
                    item.TotalStats.Strength + "|" +
                    item.TotalStats.Stamina + "|" +
                    item.TotalStats.Intelligence + "|" +
                    item.TotalStats.Dexterity + "|" +
                    item.TotalStats.FireResist + "|" +
                    item.TotalStats.WaterResist + "|" +
                    item.TotalStats.EarthResist + "|" +
                    item.TotalStats.AirResist + "|" +
                    item.TotalStats.SpiritResist + "|" +
                    item.MinLevel + "|" +
                    item.MaxLevel + "|" +
                    ItemTemplate.FigureClassRestrictions(world, item.ClassRestrictions) +
                    "0" + "|" + // gm access
                    "0" + "|" + // gender, always 0 since we don't care about gender
                    (spellEffect is null ? "" : spellEffect.Name + ';' + string.Join(";", spellEffect.GetItemDescription(world))) + "|" +
                    spellEffectChance + "|" +
                    item.BodyType + "|" +
                    (int)item.UseType + "|" +
                    0 + "|" + // not sure
                    item.GraphicR + "|" +
                    item.GraphicG + "|" +
                    item.GraphicB + "|" +
                    item.GraphicA + "|" +
                    // The name the client labels Value with. No vendor is in scope here, so
                    // this is the item's own currency - which is the right answer anyway,
                    // since an item override wins wherever it is traded (CurrencyHandler.cs:41).
                    world.CurrencyHandler.Resolve(item.Template, null).Name + "|" +
                    ExtraStatsPayload(item.TotalStats) + "|" +
                    // Trailing fields are appended so clients predating them keep parsing.
                    // MinExperience gates on Experience + ExperienceSold >= MinExperience
                    // (Player.cs:1586); the bound flag feeds the client's tooltip and the
                    // confirm before enchanting an unbound item; then the title colour,
                    // surname colour and enchant level for the client's name parts, then the
                    // glow colour.
                    item.MinExperience + "|" +
                    (item.IsBound ? 1 : 0) + "|" +
                    (item.Title?.Color ?? "") + "|" +
                    (item.Surname?.Color ?? "") + "|" +
                    item.EnchantLevel + "|" +
                    item.GlowColor;
        };

        /// <summary>The vendor is threaded in only to name the currency: a credit dealer's
        /// stock carries no item-level currency, so the label has to come from the NPC.</summary>
        public static Func<ItemTemplate, GameWorld, NPC?, int, long, string> VendorItemSlot = (item, world, vendor, slotId, stack) =>
        {
            var spellEffect = item.SpellEffect;
            int spellEffectChance = (int)item.SpellEffectChance;
            if (item.LearnSpellID != 0)
            {
                var spell = world.SpellHandler.GetSpell(item.LearnSpellID);
                spellEffect = spell?.SpellEffect;
                spellEffectChance = 100;
            }

            return slotId + "|" +
                    item.GraphicTile + "|" +
                    item.GraphicFile + "|" +
                    "" + "|" + // title
                    item.Name + "|" +
                    "" + "|" + //surname
                    stack + "|" +
                    item.Value + "|" +
                    item.Flags + "|" +
                    item.Description + "|" +
                    item.WeaponDamage + "|" +
                    item.WeaponDamage + "|" +
                    (item.WeaponDamage > 0 ? item.WeaponDelay : 0) + "|" +
                    (int)item.Type + "|" +
                    item.BaseStats.AC + "|" +
                    item.BaseStats.HP + "|" +
                    item.BaseStats.MP + "|" +
                    item.BaseStats.SP + "|" +
                    item.BaseStats.Strength + "|" +
                    item.BaseStats.Stamina + "|" +
                    item.BaseStats.Intelligence + "|" +
                    item.BaseStats.Dexterity + "|" +
                    item.BaseStats.FireResist + "|" +
                    item.BaseStats.WaterResist + "|" +
                    item.BaseStats.EarthResist + "|" +
                    item.BaseStats.AirResist + "|" +
                    item.BaseStats.SpiritResist + "|" +
                    item.MinLevel + "|" +
                    item.MaxLevel + "|" +
                    ItemTemplate.FigureClassRestrictions(world, item.ClassRestrictions) +
                    "0" + "|" + // gm access
                    "0" + "|" + // gender, always 0 since we don't care about gender
                    (spellEffect is null ? "" : spellEffect.Name + ';' + string.Join(";", spellEffect.GetItemDescription(world))) + "|" +
                    spellEffectChance + "|" +
                    item.BodyType + "|" +
                    (int)item.UseType + "|" +
                    0 + "|" + // not sure
                    item.GraphicR + "|" +
                    item.GraphicG + "|" +
                    item.GraphicB + "|" +
                    item.GraphicA + "|" +
                    world.CurrencyHandler.Resolve(item, vendor).Name + "|" +
                    ExtraStatsPayload(item.BaseStats) + "|" +
                    item.MinExperience;
        };

        public static Func<Window, Item, GameWorld, int, long, string> BankSlot = (window, item, world, slotId, stack) =>
        {
            return "SBS" + ItemSlot(item, world, slotId, stack);
        };

        public static Func<Window, int, string> ClearBankSlot = (window, slotId) =>
        {
            return "CBS" + slotId;
        };

        public static Func<Window, Item, GameWorld, int, long, string> GenericWindowSlot =
            (window, item, world, slotId, stack) =>
                "GWS" + window.ID + "|" + ItemSlot(item, world, slotId, stack);

        public static Func<Window, int, string> ClearGenericWindowSlot = (window, slotId) =>
            "GWC" + window.ID + "," + slotId;

        public static Func<Item, GameWorld, int, long, string> InventorySlot = (item, world, slotId, stack) =>
        {
            return "SIS" + ItemSlot(item, world, slotId, stack);
        };

        public static Func<int, string> ClearInventorySlot = (slotId) =>
        {
            return "CIS" + slotId;
        };

        public static Func<Item, GameWorld, int, long, string> EquipSlot = (item, world, slotId, stack) =>
        {
            return "SIS" + ItemSlot(item, world, slotId + 31, stack);
        };

        public static Func<int, string> ClearEquipSlot = (slotId) =>
        {
            return "CIS" + (slotId + 31);
        };

        public static Func<Window, Item, GameWorld, int, long, string> CombineSlot = (window, item, world, slotId, stack) =>
        {
            return "SCS" + ItemSlot(item, world, slotId, stack);
        };

        public static Func<Window, int, string> ClearCombineSlot = (window, slotId) =>
        {
            return "CCS" + slotId;
        };


        public static Func<Window, ItemTemplate, GameWorld, int, long, string> VendorSlot = (window, item, world, slotId, stack) =>
        {
            return "SVS" + VendorItemSlot(item, world, window.NPC!, slotId, stack);
        };

        public static Func<string> ClearVendor = () =>
        {
            return "VCL";
        };

        public static Func<Spell?, int, int, long, string> SpellSlot = (spell, slotId, targetType, remainingMs) =>
        {
            if (spell is null)
            {
                return "SSS" + slotId + ",,0,0,0,0,0,0,0";
            }

            return "SSS" + slotId + "," +
                    spell.Name + "," +
                    spell.SpellEffect.Animation + "," +
                    "1000," +
                    "0," +
                    targetType + "," +
                    spell.Graphic + "," +
                    spell.GraphicFile + "," +
                    spell.Aether + "," +
                    remainingMs + "," +
                    (spell.GroundTargetable ? 1 : 0) + "," +
                    (int)spell.SpellEffect.TargetType + "," +
                    spell.SpellEffect.TargetSize + "," +
                    spell.SpellEffect.ZoneStyle;
        };

        public static Func<int, long, string> SpellCooldownRemaining = (slotId, remainingMs) =>
        {
            return "CDR" + slotId + "," + remainingMs;
        };

        public static Func<Player?, int, string> GroupUpdate = (player, index) =>
        {
            if (player is null)
            {
                return "GUD" + index + ",0,,0,";
            }

            return "GUD" + index + "," + player.LoginID + "," + player.Name + "," + player.Level + "," + player.Class.ClassName;
        };

        public static Func<Buff?, int, long, long, string> BuffBar = (buff, index, remainingMs, totalMs) =>
        {
            if (buff is null)
            {
                return "BUF" + index;
            }

            // The client splits this row on commas, so an unsanitised name would shift the fields.
            string name = CustomItem.SanitizeName(buff.SpellEffect.Name) ?? "";
            return "BUF" + index + "," + buff.SpellEffect.BuffGraphic + "," + buff.SpellEffect.BuffGraphicFile + "," + name + "," + remainingMs + "," + totalMs;
        };

        public static Func<Player, Buff, long, long, string> PartyBuff = (player, buff, remainingMs, totalMs) =>
        {
            return "PBA" + player.LoginID + "," + buff.SpellEffect.ID + "," + buff.SpellEffect.BuffGraphic + "," + buff.SpellEffect.BuffGraphicFile + "," + remainingMs + "," + totalMs + "," + buff.SpellEffect.Name;
        };

        public static Func<Player, int, string> PartyBuffRemove = (player, effectId) =>
        {
            return "PBR" + player.LoginID + "," + effectId;
        };

        public static Func<Player, string> PartyBuffClear = (player) =>
        {
            return "PBC" + player.LoginID;
        };

        public static Func<Window, string> MakeWindow = (window) =>
        {
            return "MKW" +
                    window.ID + "," +
                    (int)window.Frame + "," +
                    window.Title + "," +
                    window.Buttons + "," +
                    (window.NPC?.LoginID ?? 0) + "," +
                    window.FrameParam1 + "," +
                    window.FrameParam2;
        };

        public static Func<Window, string> EndWindow = (window) =>
        {
            return "ENW" + window.ID;
        };

        public static Func<int, string> CloseWindow = (windowId) =>
        {
            return "CLW" + windowId;
        };

        // breakPercent is the shatter chance of an unprotected attempt; the client asks before sending EWC when it is above 0.
        public static Func<int, int, int, int, int, int, List<string>, string> EnchantPreview =
            (windowId, itemSlot, essenceSlot, protectionSlot, canEnchant, breakPercent, lines) =>
            {
                var sb = new StringBuilder("EWP" + windowId + "," + itemSlot + "," + essenceSlot + "," + protectionSlot + "," + canEnchant + "," + breakPercent);
                foreach (string line in lines)
                    sb.Append('|').Append(line);
                return sb.ToString();
            };

        // Prompt is the last field so it may contain '|'; the client splits with a field limit.
        public static Func<int, (int Sheet, int Graphic, int R, int G, int B, int A), long, long, long, string, string> AmountInfo =
            (windowId, icon, min, max, def, prompt) =>
            {
                return $"AMI{windowId}|{icon.Sheet}|{icon.Graphic}|{icon.R}|{icon.G}|{icon.B}|{icon.A}|{min}|{max}|{def}|{prompt}";
            };

        // Button and default text are pipe-stripped; prompt is the last field so it may contain '|'.
        public static Func<int, int, string, string, string, string> TextInputInfo =
            (windowId, maxLength, buttonText, defaultText, prompt) =>
            {
                return $"TXI{windowId}|{maxLength}|{buttonText.Replace("|", "")}|{defaultText.Replace("|", "")}|{prompt}";
            };
    }
}
