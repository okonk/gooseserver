using System.Collections;
using System.Text;

using Goose.Events;
using Goose.Scripting;

namespace Goose
{
    /**
     * ItemHandler, handles item templates/items
     *
     */
    public class ItemHandler
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        private Dictionary<int, ItemTemplate> templates;
        private Dictionary<int, Item> items;
        private Dictionary<int, ItemModifier> titles;
        private Dictionary<int, ItemModifier> surnames;
        private readonly HashSet<int> unknownModifierIds = new();

        private int currentid = 5002;

        public ItemHandler()
        {
            this.templates = [];
            this.items = [];
            this.titles = [];
            this.surnames = [];
        }

        /// <summary>
        /// Gets/sets the next available item id
        /// </summary>
        public int CurrentID
        {
            get => this.currentid;
            set { this.currentid = value; }
        }

        public IEnumerable<ItemTemplate> GetTemplates()
        {
            return templates.Values;
        }

        public IEnumerable<Item> GetItems()
        {
            return items.Values;
        }

        /**
         * LoadTemplates, loads item templates
         *
         */
        public void LoadTemplates(GameWorld world)
        {
            world.Database.Execute(conn =>
            {
                using var command = conn.CreateCommand();
                command.CommandText = "SELECT * FROM item_templates";
                using var reader = command.ExecuteReader();

                while (reader.Read())
                {
                    int templateId = reader.GetInt32("item_template_id");
                    ItemTemplate template = this.GetTemplate(templateId) ?? new ItemTemplate();

                    template.ID = templateId;
                    template.Type = (ItemTemplate.ItemTypes)reader.GetInt32("item_type");
                    template.Slot = (ItemTemplate.ItemSlots)reader.GetInt32("item_slot");
                    template.UseType = (ItemTemplate.UseTypes)reader.GetInt32("item_usetype");
                    template.Name = reader.GetString("item_name");
                    template.Description = reader.GetString("item_description");

                    template.BaseStats = new AttributeSet();
                    template.BaseStats.HP = reader.GetInt64("player_hp");
                    template.BaseStats.MP = reader.GetInt64("player_mp");
                    template.BaseStats.SP = reader.GetInt64("player_sp");
                    template.BaseStats.AC = reader.GetInt32("stat_ac");
                    template.BaseStats.Strength = reader.GetInt32("stat_str");
                    template.BaseStats.Stamina = reader.GetInt32("stat_sta");
                    template.BaseStats.Intelligence = reader.GetInt32("stat_int");
                    template.BaseStats.Dexterity = reader.GetInt32("stat_dex");
                    template.BaseStats.FireResist = reader.GetInt32("res_fire");
                    template.BaseStats.AirResist = reader.GetInt32("res_air");
                    template.BaseStats.EarthResist = reader.GetInt32("res_earth");
                    template.BaseStats.SpiritResist = reader.GetInt32("res_spirit");
                    template.BaseStats.WaterResist = reader.GetInt32("res_water");

                    template.MinLevel = reader.GetInt32("min_level");
                    template.MaxLevel = reader.GetInt32("max_level");
                    template.MinExperience = reader.GetInt64("min_experience");
                    template.MaxExperience = reader.GetInt64("max_experience");

                    template.WeaponDamage = reader.GetInt32("weapon_damage");
                    template.WeaponDelay = reader.GetInt32("weapon_delay");
                    template.Value = reader.GetInt64("item_value");
                    template.GraphicTile = reader.GetInt32("graphic_tile");
                    template.GraphicFile = reader.GetInt32("graphic_file");
                    template.GraphicEquipped = reader.GetInt32("graphic_equip");
                    template.GraphicR = reader.GetInt32("graphic_r");
                    template.GraphicG = reader.GetInt32("graphic_g");
                    template.GraphicB = reader.GetInt32("graphic_b");
                    template.GraphicA = reader.GetInt32("graphic_a");
                    template.ClassRestrictions = reader.GetInt64("class_restrictions");

                    template.IsLore = reader.GetString("lore") != "0";
                    template.IsBindOnPickup = reader.GetString("bindonpickup") != "0";
                    template.IsBindOnEquip = reader.GetString("bindonequip") != "0";
                    template.IsEvent = reader.GetString("event") != "0";

                    template.StackSize = reader.GetInt32("stack_size");
                    template.BodyState = reader.GetInt32("body_state");

                    template.SpellEffectID = reader.GetInt32("spell_effect_id");
                    template.SpellEffect = world.SpellHandler.GetSpellEffect(template.SpellEffectID)!;
                    if (template.SpellEffectID != 0 && template.SpellEffect is null)
                    {
                        log.Warn("item template {0} ({1}): bad spell effect id {2}", template.Name, template.ID, template.SpellEffectID);
                        continue;
                    }
                    template.SpellEffectChance = reader.GetDouble("spell_effect_chance");
                    template.LearnSpellID = reader.GetInt32("learn_spell_id");

                    template.Credits = reader.GetInt32("credits_value");
                    template.CurrencyId = CurrencyHandler.ParseTemplateCurrencyId(reader.GetString("currency_id"));
                    template.Properties = ParseTemplateProperties(reader.GetString("properties"), template.ID);
                    if (template.Properties.GetValueOrDefault(ParticleName.PropertyKey) is not null &&
                        ParticleName.From(template.Properties) is null)
                    {
                        log.Warn("item template {0} ({1}): invalid particle name {2}", template.Name, template.ID,
                            template.Properties[ParticleName.PropertyKey]);
                    }

                    string scriptPath = reader.GetString("script_path");
                    if (!string.IsNullOrEmpty(scriptPath))
                    {
                        template.Script = world.ScriptHandler.GetScript<IItemScript>(scriptPath);
                    }

                    template.ScriptParams = reader.GetString("script_params");

                    this.templates[template.ID] = template;
                }
            });
        }

        internal static PropertiesDictionary ParseTemplateProperties(string json, int templateId)
        {
            if (string.IsNullOrWhiteSpace(json)) return new PropertiesDictionary();

            try
            {
                return JsonHelper.Deserialize<PropertiesDictionary>(json) ?? new PropertiesDictionary();
            }
            catch (Exception e)
            {
                log.Error(e, "item_templates: item template {0} has unreadable properties: {1}", templateId, json);
                return new PropertiesDictionary();
            }
        }

        public int LoadTitles(GameWorld world)
        {
            world.Database.Execute(conn =>
            {
                using var command = conn.CreateCommand();
                command.CommandText = "SELECT * FROM item_titles";

                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    var title = ItemModifier.FromReader(reader, world, this.titles);
                    this.titles[title.Id] = title;
                }
            });

            return this.titles.Count;
        }

        public int LoadSurnames(GameWorld world)
        {
            world.Database.Execute(conn =>
            {
                using var command = conn.CreateCommand();
                command.CommandText = "SELECT * FROM item_surnames";

                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    var surname = ItemModifier.FromReader(reader, world, this.surnames);
                    this.surnames[surname.Id] = surname;
                }
            });

            return this.surnames.Count;
        }

        /**
         * TemplateCount, returns item template count
         *
         */
        public int TemplateCount { get => this.templates.Count; }

        public int TitleCount { get => this.titles.Count; }
        public int SurnameCount { get => this.surnames.Count; }

        /**
         * GetTemplate, returns template by id
         */
        public ItemTemplate? GetTemplate(int id)
        {
            if (this.templates.TryGetValue(id, out ItemTemplate? template))
                return template;

            return null;
        }

        public ItemTemplate? GetTemplateVariant(int baseTemplateId, int dimension)
        {
            if (dimension == 0)
                return this.GetTemplate(baseTemplateId);

            foreach (var template in this.templates.Values)
            {
                if (template.BaseTemplateID == baseTemplateId && template.Dimension == dimension)
                    return template;
            }

            return null;
        }

        internal static bool Validate(ItemTemplate template)
        {
            return template is not null && template.BaseStats is not null && !string.IsNullOrWhiteSpace(template.Name);
        }

        /// <summary>Registers a generated template. Mirrors NPCHandler.AddTemplate
        /// (NPCHandler.cs:231) and SpellHandler.AddSpell. Overwrites silently, so callers
        /// generating ids must check GetTemplate first.</summary>
        public void AddTemplate(ItemTemplate template)
        {
            if (!Validate(template))
            {
                log.Error("Refusing item template {0}: missing Name or BaseStats", template?.ID);
                return;
            }

            this.templates[template.ID] = template;
        }

        public void AddTitle(ItemModifier title)
        {
            this.titles[title.Id] = title;
        }

        public void AddSurname(ItemModifier surname)
        {
            this.surnames[surname.Id] = surname;
        }

        public ItemModifier? GetTitle(int id)
        {
            return this.titles.TryGetValue(id, out ItemModifier? title) ? title : null;
        }

        public ItemModifier? GetSurname(int id)
        {
            return this.surnames.TryGetValue(id, out ItemModifier? surname) ? surname : null;
        }

        public void AddAndAssignId(Item item, GameWorld world)
        {
            item.ItemID = this.CurrentID;
            this.CurrentID++;

            try
            {
                item.Script?.Object.OnCreateEvent(item, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Item OnCreateEvent {0} ({1}) Exception", item.Name, item.TemplateID);
            }

            this.items[item.ItemID] = item;
        }

        public void AddItem(Item item, GameWorld world)
        {
            if (item.ItemID >= this.CurrentID)
            {
                this.CurrentID = item.ItemID + 1;
            }

            this.items[item.ItemID] = item;
        }

        /**
         * AttachLoadedItem, resolves a deserialized slot against the live world.
         *
         * item and template must be non-null; the caller already handled discards.
         * Publishes the item last so no other code sees a half-resolved item. Sends no
         * packets and saves nothing.
         *
         */
        public void AttachLoadedItem(Item item, ItemTemplate template, GameWorld world)
        {
            item.Template = template;

            if (item.HasProperty(ItemProperty.TitleId))
            {
                int id = item.GetProperty<int>(ItemProperty.TitleId);
                ItemModifier? title = GetTitle(id);
                if (title is null)
                    this.LogUnknownModifier("title", id);
                else
                    item.SetModifierRef(ItemProperty.TitleId, title);
            }

            if (item.HasProperty(ItemProperty.SurnameId))
            {
                int id = item.GetProperty<int>(ItemProperty.SurnameId);
                ItemModifier? surname = GetSurname(id);
                if (surname is null)
                    this.LogUnknownModifier("surname", id);
                else
                    item.SetModifierRef(ItemProperty.SurnameId, surname);
            }

            // Convert only unconverted (old-format) items: re-parsing an already
            // converted item's composed name could split off text the player sees.
            if (item.BaseName is null)
                ConvertLegacyName(item);

            item.RefreshStats(world.Settings);
            this.AddItem(item, world);
        }

        /// <summary>Splits a pre-conversion saved name into BaseName plus modifier ids.
        /// Only called while BaseName is still null; the visible name must not change.</summary>
        public void ConvertLegacyName(Item item)
        {
            string saved = item.SavedName;

            string levelStripped = saved;
            int level = Enchanting.Level(item);
            if (level > 0)
            {
                string suffix = $" +{level}";
                if (saved.EndsWith(suffix))
                    levelStripped = saved[..^suffix.Length];
            }

            string stripped = levelStripped;
            bool hide = false;

            if (item.HasProperty(ItemProperty.TitleId))
            {
                if (item.Title is { } title && levelStripped.StartsWith(title.Name + " "))
                    stripped = levelStripped[(title.Name.Length + 1)..];
                else
                    hide = true;
            }

            if (item.HasProperty(ItemProperty.SurnameId))
            {
                if (item.Surname is { } surname && stripped.EndsWith(" " + surname.Name))
                    stripped = stripped[..^(surname.Name.Length + 1)];
                else
                    hide = true;
            }

            // A modifier renamed or deleted before conversion keeps its old text in the
            // base name: the player still sees it today, and hiding the modifier names
            // stops the resolved reference from rewriting it.
            item.BaseName = hide ? levelStripped : stripped;
            item.HideModifierNames = hide;
        }

        private void LogUnknownModifier(string kind, int id)
        {
            // The id is kept so a restored modifier resolves again; warn once per id.
            if (this.unknownModifierIds.Add(id))
                log.Warn("loaded item references unknown {0} id {1}; kept the id so it resolves again if the modifier is restored", kind, id);
        }

        /**
         * GetGold, returns item for gold
         *
         */
        public Item? GetGold(GameWorld world)
        {
            if (this.items.TryGetValue(world.Settings.ItemIDStartpoint + world.Settings.GoldItemID, out Item? gold))
                return gold;

            log.Error("gold item template {0} not found; gold items disabled", world.Settings.GoldItemID);
            return null;
        }

        /// <summary>
        /// Called after reloading item templates to update stats
        /// </summary>
        /// <param name="world"></param>
        public void RefreshItemStats(GameWorld world)
        {
            foreach (var item in GetItems())
            {
                item.RefreshStats(world.Settings);
            }
        }

        /// <summary>Returns an item to template state: no title, no surname, no modifier
        /// stats, no modifier weapon damage. Safe to call repeatedly.
        ///
        /// Every field a modifier can write has to be listed here. ItemModifier.ApplyStats
        /// runs through ItemModifierScript.csx's AddStats (`:60-80`), which writes
        /// StatMultiplier, WeaponDamage and BaseStats — WeaponDamage included, and
        /// RefreshStats folds it into TotalWeaponDamage (`Item.cs:256`). Forget it and
        /// repeated paid rerolls stack weapon damage without bound.
        ///
        /// Deliberately not built on Item.LoadFromTemplate, which accumulates rather than
        /// assigns (TotalStats += template.BaseStats, Item.cs:159) and would double-count
        /// the template's stats on a second call.
        ///
        /// Enchant keys (EnchantEarth..EnchantMaxLoss) are deliberately preserved: enchanting
        /// is independent of the title/surname reroll, and the +N suffix is re-applied from them.</summary>
        public void ResetModifiers(Item item, GooseSettings settings)
        {
            item.SetModifierRef(ItemProperty.TitleId, null);
            item.SetModifierRef(ItemProperty.SurnameId, null);
            item.BaseName = item.Template.Name;
            item.HideModifierNames = false;
            item.BaseStats = new AttributeSet();
            item.WeaponDamage = 0;
            item.StatMultiplier = 1;
            item.RefreshStats(settings);
        }

        public void SetModifier(Item item, ItemProperty kind, ItemModifier? modifier, GameWorld world)
        {
            ItemModifier? title = kind == ItemProperty.TitleId ? modifier : CurrentModifier(item, ItemProperty.TitleId);
            ItemModifier? surname = kind == ItemProperty.SurnameId ? modifier : CurrentModifier(item, ItemProperty.SurnameId);

            item.BaseStats = new AttributeSet();
            item.WeaponDamage = 0;
            item.StatMultiplier = 1;

            item.SetModifierRef(ItemProperty.SurnameId, surname);
            item.SetModifierRef(ItemProperty.TitleId, title);

            surname?.ApplyStats(item, world);
            title?.ApplyStats(item, world);

            item.RefreshStats(world.Settings);
        }

        private ItemModifier? CurrentModifier(Item item, ItemProperty kind)
        {
            if (!item.HasProperty(kind)) return null;
            int id = item.GetProperty<int>(kind);
            return kind == ItemProperty.TitleId ? GetTitle(id) : GetSurname(id);
        }

        public void RollTitleAndSurname(Item item, GameWorld world, bool rollNative = true)
        {
            // Above the use-type filter deliberately: a script-owned item (dimension tomes)
            // must be able to claim the roll even when nothing native would apply to it.
            if (item.Script is not null)
            {
                try
                {
                    if (item.Script.Object.OnRollModifiersEvent(item, world)) return;
                }
                catch (Exception e)
                {
                    log.Error(e, "Exception in OnRollModifiersEvent for template {templateId}", item.TemplateID);
                }
            }

            if (!rollNative)
                return;

            if (item.UseType != ItemTemplate.UseTypes.Armor && item.UseType != ItemTemplate.UseTypes.Weapon)
                return;

            if (world.RollChance(world.Settings.ItemSurnameChancePercent))
            {
                var surname = RollModifier(item, surnames.Values, world);
                if (surname is not null)
                {
                    item.SetModifierRef(ItemProperty.SurnameId, surname);
                    surname.ApplyStats(item, world);
                }
            }

            if (world.RollChance(world.Settings.ItemTitleChancePercent))
            {
                var title = RollModifier(item, titles.Values, world);
                if (title is not null)
                {
                    item.SetModifierRef(ItemProperty.TitleId, title);
                    title.ApplyStats(item, world);
                }
            }
        }

        private ItemModifier? RollModifier(Item item, IReadOnlyCollection<ItemModifier> allModifiers, GameWorld world)
        {
            var candidates = new List<ItemModifier>();

            foreach (var modifier in allModifiers)
            {
                if (modifier.ModifierAppliesToItem(item, world) && world.RollChance(modifier.Chance))
                    candidates.Add(modifier);
            }

            return candidates.Count == 0
                ? null
                : candidates[world.Random.Next(candidates.Count)];
        }
    }
}
