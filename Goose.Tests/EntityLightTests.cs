using Goose.Lighting;
using Goose.Testing;

namespace Goose.Tests;

public class EntityLightTests : IDisposable
{
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly TestWorldFixture.CapturingPlayer player;
    private readonly TestWorldFixture.CapturingPlayer watcher;

    public EntityLightTests()
    {
        map = fixture.AddBaseMap(1, "Town");
        player = OnMap(7, 2, 2);
        watcher = OnMap(8, 3, 3);
    }

    public void Dispose() => fixture.Dispose();

    private TestWorldFixture.CapturingPlayer OnMap(int loginId, int x, int y)
    {
        var p = fixture.CommandPlayerOn(map, x, y);
        p.LoginID = loginId;
        map.Players.Add(p);
        return p;
    }

    private static Dictionary<string, object?> Json(int radius, double intensity, string color)
        => new() { ["radius"] = (long)radius, ["intensity"] = intensity, ["color"] = color };

    private Item Lantern(int id, int radius, ItemTemplate.ItemSlots slot = ItemTemplate.ItemSlots.OneHanded)
    {
        var template = fixture.AddBaseItemTemplate(id, "Lantern" + id, ItemTemplate.UseTypes.Weapon, t =>
        {
            t.Slot = slot;
            t.Properties = new PropertiesDictionary { ["light"] = Json(radius, 0.8, "#ffc070") };
        });
        var item = new Item();
        item.LoadFromTemplate(template);
        fixture.World.ItemHandler.AddAndAssignId(item, fixture.World);
        Assert.True(player.Inventory.AddItem(item, 1, fixture.World));
        return item;
    }

    private static List<string> Lgt(TestWorldFixture.CapturingPlayer p)
        => p.Sent.Select(s => s.TrimEnd('\x1')).Where(s => s.StartsWith("LGT")).ToList();

    [Fact]
    public void LgtPacket_Format()
    {
        player.Lights.Set(new LightSourceKey(LightSourceType.Script, 0), new LightState(96, 0.8, 0xFFC070FFu, 2));

        Assert.Equal("LGT7,96,800,4290801919,0", P.Light(player));
    }

    [Fact]
    public void MakeCharacter_AppendsLgtOnlyWithALight()
    {
        Assert.DoesNotContain("LGT", P.MakeCharacter(player));

        player.Lights.Set(new LightSourceKey(LightSourceType.Script, 0), new LightState(96, 0.8, 0xFFC070FFu, 2));

        string[] packets = P.MakeCharacter(player).Split('\x1');
        Assert.Equal(2, packets.Length);
        Assert.StartsWith("MKC7,", packets[0]);
        Assert.Equal("LGT7,96,800,4290801919,0", packets[1]);
    }

    [Fact]
    public void EquipAndUnequip_EachSendOneLgtToTheWearerAndPlayersInRange()
    {
        Item lantern = Lantern(300, 96);

        Assert.True(player.Inventory.Equip(lantern, fixture.World));
        Assert.Equal(new[] { "LGT7,96,800,4290801919,0" }, Lgt(player));
        Assert.Equal(new[] { "LGT7,96,800,4290801919,0" }, Lgt(watcher));

        Assert.True(player.Inventory.Unequip(Inventory.EquipSlots.Weapon, fixture.World));
        Assert.Equal("LGT7,0,0,0,0", Lgt(player).Last());
        Assert.Equal(2, Lgt(watcher).Count);
    }

    [Fact]
    public void SwappingLanterns_SendsOneChange()
    {
        Assert.True(player.Inventory.Equip(Lantern(300, 96), fixture.World));
        player.Sent.Clear();

        Assert.True(player.Inventory.Equip(Lantern(301, 128), fixture.World));

        Assert.Equal(new[] { "LGT7,128,800,4290801919,0" }, Lgt(player));
    }

    [Fact]
    public void ItemsWithoutLight_SendNoLgt()
    {
        var template = fixture.AddBaseItemTemplate(302, "Sword", ItemTemplate.UseTypes.Weapon, t => t.Slot = ItemTemplate.ItemSlots.OneHanded);
        var sword = new Item();
        sword.LoadFromTemplate(template);
        fixture.World.ItemHandler.AddAndAssignId(sword, fixture.World);
        Assert.True(player.Inventory.AddItem(sword, 1, fixture.World));

        Assert.True(player.Inventory.Equip(sword, fixture.World));

        Assert.Empty(Lgt(player));
    }

    [Fact]
    public void ScriptLight_OverridesEquipmentAndClearsBack()
    {
        Assert.True(player.Inventory.Equip(Lantern(300, 96), fixture.World));

        player.SetLight(new LightState(40, 1, 0x8FC8FFFFu, LightState.OverridePriority), fixture.World);
        Assert.Equal(40, player.Lights.Current?.Radius);

        player.SetLight(null, fixture.World);
        Assert.Equal(96, player.Lights.Current?.Radius);
        Assert.Equal("LGT7,96,800,4290801919,0", Lgt(watcher).Last());
    }

    [Fact]
    public void SpawnProperty_GivesAnNpcALight()
    {
        var template = fixture.AddNpcTemplate(50, "Torchbearer");
        var props = new PropertiesDictionary { ["light"] = Json(96, 0.9, "#ff9a40") };

        NPC npc = fixture.SpawnNpc(map, 5, 5, template, properties: props);

        Assert.Equal(new LightState(96, 0.9, 0xFF9A40FFu, LightState.TemplatePriority), npc.Lights.Current);
        Assert.Contains("\x1LGT" + npc.LoginID + ",96,900,", P.MakeNPCCharacter(npc));
    }

    [Fact]
    public void SpawnPropertyNull_MeansNoLight()
    {
        var template = fixture.AddNpcTemplate(50, "Guard");

        NPC npc = fixture.SpawnNpc(map, 5, 5, template, properties: new PropertiesDictionary { ["light"] = null! });

        Assert.Null(npc.Lights.Current);
        Assert.DoesNotContain("LGT", P.MakeNPCCharacter(npc));
    }

    [Fact]
    public void TorchPreset_SendsItsFlicker()
    {
        var template = fixture.AddNpcTemplate(51, "Torchbearer");

        NPC npc = fixture.SpawnNpc(map, 5, 5, template, properties: new PropertiesDictionary { ["light"] = "torch" });

        Assert.EndsWith(",149", P.Light(npc));
    }

    [Fact]
    public void TemplateProperties_GiveEveryspawnALight()
    {
        var template = fixture.AddNpcTemplate(52, "Torchbearer", t => t.Properties = new PropertiesDictionary { ["light"] = "torch" });

        NPC npc = fixture.SpawnNpc(map, 5, 5, template);

        Assert.Equal(LightState.Presets["torch"] with { Priority = LightState.TemplatePriority }, npc.Lights.Current);
    }

    [Fact]
    public void SpawnProperties_OverrideTemplateProperties()
    {
        var template = fixture.AddNpcTemplate(53, "Torchbearer", t => t.Properties = new PropertiesDictionary { ["light"] = "torch", ["hideName"] = true });

        NPC dark = fixture.SpawnNpc(map, 5, 5, template, properties: new PropertiesDictionary { ["light"] = null! });
        NPC bright = fixture.SpawnNpc(map, 6, 6, template, properties: new PropertiesDictionary { ["light"] = "campfire" });

        Assert.Null(dark.Lights.Current);
        Assert.True(dark.HideName);
        Assert.Equal(LightState.Presets["campfire"].Radius, bright.Lights.Current?.Radius);
    }

    [Fact]
    public void NpcProperties_AreACopy()
    {
        var template = fixture.AddNpcTemplate(54, "Guard", t => t.Properties = new PropertiesDictionary { ["light"] = "lamp" });
        var spawn = new PropertiesDictionary { ["facing"] = 2L };

        NPC npc = fixture.SpawnNpc(map, 5, 5, template, properties: spawn);
        npc.Properties["state"] = "x";

        Assert.False(template.Properties.ContainsKey("state"));
        Assert.False(spawn.ContainsKey("state"));
        Assert.Equal("lamp", npc.Properties["light"]);
    }
}
