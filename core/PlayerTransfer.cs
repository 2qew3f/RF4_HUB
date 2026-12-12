namespace Rf4Hub;

public record PlayerChoice(string Id, string Name, int Level);
public record PlayerPair(PlayerChoice[] Sources, PlayerChoice[] Targets);

public sealed partial class Vault
{
    private static PlayerChoice[] PlayerList(SaveDatabase db) =>
        db.Rows("SELECT uid || ':' || level || ':' || name FROM profile ORDER BY uid").Select(row =>
        {
            var parts = row.Split(':', 3);
            Require(parts.Length == 3 && long.TryParse(parts[0], out _) && int.TryParse(parts[1], out _),
                "角色信息无法识别。");
            return new PlayerChoice(parts[0], parts[2], int.Parse(parts[1]));
        }).ToArray();

    public PlayerPair TransferPlayers(TransferRequest request, Work work)
    {
        Require(request.IsSql && request.Source != request.Target, "请选择两个不同的环境。");
        using var stage = new Stage(this);
        var source = Combine(stage.Path, "input");
        var target = Combine(stage.Path, "target");
        if (request.Backup.Length == 0) CopyProgress(request.Source, source, work);
        else
        {
            var point = State.Backups.SingleOrDefault(b => b.Id == request.Backup && b.WorldId == request.Source);
            Require(point != null, "所选备份不存在。");
            RestoreProgress(point.Id, source, point.Setup, work);
        }
        CopyProgress(request.Target, target, work);
        using var a = new SaveDatabase(Combine(source, MainDb));
        using var b = new SaveDatabase(Combine(target, MainDb));
        var result = new PlayerPair(PlayerList(a), PlayerList(b));
        Require(result.Sources.Length > 0 && result.Targets.Length > 0, "两个环境都需要已有角色。");
        return result;
    }

    // Only transfer fields with no item, device, account, or server-specific references.
    private static readonly (string Table, string Columns)[] PlayerTables = [
        ("skill", "skill_id,points"), ("skill_node", "node_id,level"),
        ("player_achievements", "ach_id,unlocked,progress,claimed,ts"),
        ("player_counters", "key,value"), ("place_access", "place,kind,ts"),
        ("player_qualifications", "rule_id,counted_json,completed_ts"),
        ("player_condition", "primary_value,secondary_value,updated_ts,comfort_value,luck_penalty")
    ];

    private static (PlayerChoice, PlayerChoice, int) CopyPlayer(string source, string target, TransferRequest request)
    {
        PlayerChoice Find(SaveDatabase db, string id) =>
            PlayerList(db).SingleOrDefault(x => x.Id == id) ?? throw new HubError("角色已变化，请重新选择。");
        PlayerChoice from;
        using (var input = new SaveDatabase(source))
        {
            input.Validate();
            from = Find(input, request.FromUid);
        }
        using var output = new SaveDatabase(target);
        output.Validate();
        var to = Find(output, request.ToUid);
        var identities = Identities.Read(output);
        Require(output.One("SELECT 1 FROM sqlite_master WHERE type='trigger' AND NOT (tbl_name='profile' AND " +
            "(sql LIKE 'CREATE TRIGGER profile_membership_exp_insert BEFORE INSERT ON profile%' OR " +
            "sql LIKE 'CREATE TRIGGER profile_membership_exp_update BEFORE UPDATE OF membership_exp ON profile%')) " +
            "AND tbl_name IN ('profile'," +
            string.Join(",", PlayerTables.Select(x => "'" + x.Table + "'")) + ") LIMIT 1") == "",
            "目标角色表含自定义触发器，无法隔离写入。");
        output.Run("ATTACH DATABASE '" + source.Replace("'", "''") + "' AS src");
        var tables = output.Tables();
        var inputs = output.Rows("SELECT name FROM src.sqlite_master WHERE type='table'").ToHashSet();
        Require(inputs.Contains("profile") && tables.Contains("profile") && inputs.Contains("skill") && tables.Contains("skill"),
            "无法识别这份 RF4 存档。");
        var fields = "level,xp,stars" + (request.Money ? ",silver,gold,bank" : "");
        long a = long.Parse(from.Id), b = long.Parse(to.Id);
        output.Run("BEGIN IMMEDIATE");
        output.Run($"UPDATE main.profile SET ({fields})=(SELECT {fields} FROM src.profile WHERE uid={a}) WHERE uid={b}");
        Require(output.One("SELECT changes()") == "1", "角色已变化，请重新选择。");
        int count = 1;
        foreach (var (table, columns) in PlayerTables)
        {
            if (!tables.Contains(table) || !inputs.Contains(table)) continue;
            var expected = ("uid," + columns).Split(',').ToHashSet();
            foreach (var schema in new[] { "main", "src" })
                Require(expected.SetEquals(output.Rows($"SELECT name FROM pragma_table_info('{table}','{schema}')")),
                    "角色表结构不同，请检查服务端版本。");
            output.Run($"DELETE FROM main.{table} WHERE uid={b}");
            output.Run($"INSERT INTO main.{table}(uid,{columns}) SELECT {b},{columns} FROM src.{table} WHERE uid={a}");
            count++;
        }
        output.Validate();
        identities.Verify(Identities.Read(output));
        Require(Find(output, to.Id).Level == from.Level, "迁移后角色等级不一致。");
        output.Run("COMMIT");
        return (from, to, count);
    }
}
