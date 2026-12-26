SELECT p.player_name, COUNT(*) AS spawns,
  SUM(l.text LIKE '%via=Command%') AS by_command,
  SUM(l.text LIKE '% ready=0.%') AS within_1s_of_cooldown,
  SUM(l.text LIKE '% refused=%') AS after_refusals,
  SUM(EXISTS (SELECT 1 FROM logs o WHERE o.log_type = 28 AND o.playerid = l.playerid AND o.rowid <> l.rowid
      AND o.log_date BETWEEN l.log_date - 1000000 AND l.log_date + 1000000)) AS own_pets_within_100ms,
  SUM(EXISTS (SELECT 1 FROM logs o WHERE o.log_type = 28 AND o.playerid <> l.playerid
      AND o.log_date BETWEEN l.log_date - 1000000 AND l.log_date + 1000000)) AS other_players_within_100ms
FROM logs l JOIN players p ON p.player_id = l.playerid
WHERE l.log_type = 28
GROUP BY l.playerid ORDER BY spawns DESC;
