using System.Collections;
using System.Text;
using System.Text.Json;
using System.Data;
using System.Data.SQLite;

namespace Goose
{
    /**
     * Inventory, handles a players inventory
     *
     */
    public class Inventory
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        public enum EquipSlots
        {
            Weapon = 1,
            Shield,
            Head,
            Chest,
            Legs,
            Feet,
            Pauldrons,
            Gloves,
            Cloak,
            Belt,
            Necklace,
            Ring1,
            Ring2,
            Mount,
            Backpack
        }

        ItemSlot?[] equipped;
        ItemSlot?[] inventory;
        ItemContainer combineContainer;
        ItemContainer backpackContainer = new(1);
        string? preservedBackpackJson;
        /**
         * The player this inventory belongs to
         */
        Player player;
        private GooseSettings settings;

        public Inventory(Player player, GooseSettings settings)
        {
            // Inventory is numbered 1 to InventorySize.
            this.inventory = new ItemSlot[settings.InventorySize + 1];
            // Equipped is numbered 1 to EquippedSize.
            this.equipped = new ItemSlot[settings.EquippedSize + 1];
            // Combine is numbered 1 to CombineBagSize.
            this.combineContainer = new ItemContainer(settings.CombineBagSize + 1);
            this.player = player;
            this.settings = settings;
        }

        public ItemContainer GetCombineBagContainer()
        {
            return this.combineContainer;
        }

        public bool HasBackpackSlot => (int)EquipSlots.Backpack <= settings.EquippedSize;

        public ItemContainer GetBackpackContainer()
        {
            return this.backpackContainer;
        }

        public Item? EquippedBackpack => HasBackpackSlot ? this.GetEquippedSlot(EquipSlots.Backpack)?.Item : null;

        public bool BackpackHasItems => this.backpackContainer.Any(slot => slot is not null);

        public bool BackpackContentsPreserved => this.preservedBackpackJson is not null;

        internal void PreserveBackpackJsonForTest(string json) => this.preservedBackpackJson = json;

        public const int MaxBackpackSlots = 500;

        public bool UpgradeBackpack(int slots, int columns, GameWorld world, ItemTemplate? template = null)
        {
            Item? item = this.EquippedBackpack;
            if (item is null) return false;
            // Hard cap: the client renders a fixed-column grid, so far beyond this a
            // GM-authored row would only attempt an absurd allocation.
            if (slots > MaxBackpackSlots) return false;
            if (slots + 1 < this.backpackContainer.MaxSlots) return false;
            if (template is not null && template.Slot != ItemTemplate.ItemSlots.Backpack) return false;

            if (template is not null) this.ChangeBackpackTemplate(item, template, world);
            item.SetBackpackSize(slots, columns);
            this.backpackContainer.Resize(slots + 1);
            this.SendEquippedSlot(EquipSlots.Backpack, world);
            foreach (var window in this.player.Windows.OfType<BackpackWindow>().ToList())
                window.Resize(this.player, world);
            return true;
        }

        private void ChangeBackpackTemplate(Item item, ItemTemplate template, GameWorld world)
        {
            this.player.RemoveStats(item.TotalStats, world);

            item.Template = template;
            item.TemplateID = template.ID;
            item.Name = template.Name;
            item.GraphicEquipped = template.GraphicEquipped;
            item.GraphicTile = template.GraphicTile;
            item.GraphicFile = template.GraphicFile;
            item.GraphicR = template.GraphicR;
            item.GraphicG = template.GraphicG;
            item.GraphicB = template.GraphicB;
            item.GraphicA = template.GraphicA;
            item.Value = template.Value;
            if (template.IsBindOnEquip || template.IsBindOnPickup) item.IsBound = true;
            item.RefreshStats(world.Settings);

            this.player.AddStats(item.TotalStats, world);
        }

        public ItemSlot?[] GetEquippedSlots()
        {
            return this.equipped;
        }

        public ItemSlot?[] GetInventorySlots()
        {
            return this.inventory;
        }

        /**
         * AddItem, adds an item to inventory
         *
         * Adds to the first stack it can fit into, otherwise the first free slot.
         * If it can't do any of these returns false.
         *
         */
        public bool AddItem(Item item, long stack, GameWorld world)
        {
            ItemSlot slot = new ItemSlot();
            slot.Item = item;
            slot.Stack = stack;
            if (item.IsBindOnPickup) item.IsBound = true;

            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                if (this.inventory[i] is not null && this.inventory[i]!.CanStack(slot))
                {
                    this.inventory[i]!.Stack += slot.Stack;
                    if (item.IsBindOnPickup) this.inventory[i]!.Item.IsBound = true;
                    this.SendSlot(i, world);

                    this.RefreshQuestIcons(world);
                    return true;
                }
            }

            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                if (this.inventory[i] is null)
                {
                    this.inventory[i] = slot;

                    this.SendSlot(i, world);
                    this.RefreshQuestIcons(world);
                    return true;
                }
            }

            return false;
        }

        // Depth, not a bool: Equip/Unequip nest AddItem/RemoveItem/Unequip calls and must
        // publish a single icon refresh for the final state, never the intermediate one.
        private int questIconRefreshDepth;
        // Set by a suppressed RefreshQuestIcons (which only fires after a real mutation),
        // so a failed compound operation that still mutated state publishes one refresh.
        private bool questIconRefreshDirty;
        // Deferred until the public Equip/Unequip returns, so hooks see the final loadout:
        // a swap unequips the old item before the new one is on.
        private List<(Item Item, bool Equipped)> pendingEquipEvents = new();

        private void RefreshQuestIcons(GameWorld world)
        {
            if (this.questIconRefreshDepth > 0)
            {
                this.questIconRefreshDirty = true;
                return;
            }

            this.questIconRefreshDirty = false;
            world.QuestHandler.RefreshIcons(this.player, world);
        }

        public void SuppressQuestIconRefresh(GameWorld world, Action operation)
        {
            this.questIconRefreshDepth++;
            try
            {
                operation();
            }
            finally
            {
                this.questIconRefreshDepth--;
            }
        }

        /**
         * SendSlot, sends information about slot i to the player who owns the inventory
         *
         * if they're in game
         *
         */
        public void SendSlot(int i, GameWorld world)
        {
            if (i < 1 || i > this.settings.InventorySize) return;

            if (this.player.State >= Player.States.LoadingMap)
            {
                ItemSlot? slot = this.inventory[i];
                if (slot is not null)
                {
                    world.Send(this.player, P.InventorySlot(slot.Item, world, i, slot.Stack));
                }
                else
                {
                    world.Send(this.player, P.ClearInventorySlot(i));
                }
            }
        }

        public int GetNumberOfFreeSlots()
        {
            int free = 0;
            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                if (this.inventory[i] is null)
                    free++;
            }

            return free;
        }

        public int GetNextFreeSlot()
        {
            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                if (this.inventory[i] is null)
                    return i;
            }

            return -1;
        }

        /**
         * SendAll, sends all slots to player
         *
         */
        public void SendAll(GameWorld world)
        {
            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                this.SendSlot(i, world);
            }

            for (int i = 1; i <= this.settings.EquippedSize; i++)
            {
                this.SendEquippedSlot((EquipSlots)i, world);
            }
        }

        /**
         * GetSlot, returns slot i
         *
         */
        public ItemSlot? GetSlot(int i)
        {
            if (i > 0 && i <= this.settings.InventorySize)
            {
                return this.inventory[i];
            }

            log.Warn("player {0} ({1}): bad inventory slot id {2}", this.player.Name, this.player.LoginID, i);
            return null;
        }

        public void SetSlot(int i, ItemSlot? slot)
        {
            this.inventory[i] = slot;
        }

        /**
         * SwapSlots, swaps the 2 slots
         *
         */
        public void SwapSlots(int fromSlotId, int toSlotId, GameWorld world)
        {
            if (fromSlotId == toSlotId) return;

            ItemSlot? fromSlot = this.GetSlot(fromSlotId);
            ItemSlot? toSlot = this.GetSlot(toSlotId);

            ItemSlot.SwapSlots(ref fromSlot, ref toSlot);

            this.SetSlot(fromSlotId, fromSlot);
            this.SetSlot(toSlotId, toSlot);

            this.SendSlot(fromSlotId, world);
            this.SendSlot(toSlotId, world);
        }

        /**
         * SplitSlots, adds items from slot 1 to slot 2
         *
         */
        public void SplitSlots(int id1, int id2, int stackSize, GameWorld world)
        {
            if (id1 <= 0 || id1 > this.settings.InventorySize ||
                id2 <= 0 || id2 > this.settings.InventorySize)
            {
                log.Warn("player {0} ({1}): slot out of range in SplitSlots {2}/{3}",
                    this.player.Name, this.player.LoginID, id1, id2);
                return;
            }

            ItemSlot? slot1 = this.GetSlot(id1);
            ItemSlot? slot2 = this.GetSlot(id2);

            if (slot1 is null) return;
            if (stackSize <= 0) return;
            if (stackSize > slot1.Stack) return;

            if (slot2 is null)
            {
                var newStack = new ItemSlot();
                newStack.Item = slot1.Item.CloneWithoutId();
                newStack.Stack = stackSize;

                if (newStack.Item.IsBindOnPickup) newStack.Item.IsBound = true;

                world.ItemHandler.AddAndAssignId(newStack.Item, world);
                this.inventory[id2] = newStack;
            }
            else if (slot2.CanStack(slot1, stackSize))
            {
                slot2.Stack += stackSize;
            }
            else
            {
                return;
            }

            if (stackSize == slot1.Stack)
                this.inventory[id1] = null;
            else
                slot1.Stack -= stackSize;

            this.SendSlot(id1, world);
            this.SendSlot(id2, world);
        }

        /**
         * Use, equip/use item at slot id if possible
         *
         * Note: Assumes slot id is valid
         *
         */
        public void Use(int id, GameWorld world)
        {
            ItemSlot? slot = this.GetSlot(id);
            if (slot is null) return;

            if (!this.player.Map.CanUseItems)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You can't use items in this map."));
                return;
            }

            if (this.player.CanUse(slot.Item, world))
            {
                if (slot.Item.UseType == ItemTemplate.UseTypes.Armor || slot.Item.UseType == ItemTemplate.UseTypes.Weapon)
                {
                    this.Equip(slot.Item, world);
                }
                else if (slot.Item.UseType == ItemTemplate.UseTypes.OneTime)
                {
                    this.UseConsumable(slot.Item, world);
                }
                else if (slot.Item.UseType == ItemTemplate.UseTypes.Scroll)
                {
                    if (this.player.LearnSpell(slot.Item.LearnSpellID, world))
                    {
                        this.RemoveItem(slot.Item, 1, world);
                    }
                }
            }
        }

        /**
         * Equip, equips item
         *
         * Returns true if item could be successfully equipped
         *
         */
        public bool Equip(Item item, GameWorld world)
        {
            bool result = false;
            this.questIconRefreshDirty = false;
            this.SuppressQuestIconRefresh(world, () => result = this.EquipCore(item, world));
            // EquipCore can mutate state (conflicting/target-slot unequip) and then fail;
            // publish the final state exactly once whenever anything changed.
            if (result || this.questIconRefreshDirty)
                this.RefreshQuestIcons(world);
            this.FlushEquipEvents(world);
            if (result && item.Slot == ItemTemplate.ItemSlots.Backpack)
                BackpackWindow.Open(world, this.player);
            return result;
        }

        private bool EquipCore(Item item, GameWorld world)
        {
            EquipSlots equipslot = this.ItemSlotToEquipSlot(item.Slot);
            if (equipslot == 0) return false;

            if (this.FindEquippedGroupSlot(item) is EquipSlots groupSlot)
            {
                if (this.GetEquippedSlot(groupSlot)!.Item.Slot == item.Slot)
                    equipslot = groupSlot;
                else if (!this.UnequipCore(groupSlot, world))
                    return false;
            }

            if (equipslot == EquipSlots.Backpack)
            {
                if (!this.HasBackpackSlot) return false;
                if (this.BackpackContentsPreserved)
                {
                    world.Send(this.player, P.Notice(NoticeType.Info, "Your backpack's contents need GM attention before you can equip a backpack."));
                    return false;
                }
            }

            // Unequip any conflicting cross-slot items (2H weapon ↔ shield) before
            // touching the target slot. This logic was duplicated in the null/else
            // branches below; it runs once here regardless.
            if (!this.UnequipConflictingSlots(item, world)) return false;

            // Unequip whatever is currently in the target slot, if anything.
            if (this.GetEquippedSlot(equipslot) is not null)
            {
                if (!this.UnequipCore(equipslot, world)) return false;
            }

            // At this point we have unequipped everything necessary to equip the item, so go and do it

            // Remove 1 of the item from inventory
            ItemSlot? slot = this.RemoveItem(item, 1, world);
            // if slot is null something went wrong
            if (slot is null)
            {
                log.Warn("player {0} ({1}): failed to remove item {2} ({3}) before equipping",
                    this.player.Name, this.player.LoginID, item.Name, item.TemplateID);
                return false;
            }

            this.equipped[(int)equipslot] = slot;
            this.pendingEquipEvents.Add((slot.Item, true));

            if (equipslot == EquipSlots.Backpack)
            {
                slot.Item.RefreshBackpackDescription();
                if (slot.Item.BackpackSlots == 0)
                {
                    log.Warn("player {0} ({1}): equipped backpack {2} ({3}) has 0 slots",
                        this.player.Name, this.player.LoginID, slot.Item.Name, slot.Item.TemplateID);
                }
                this.backpackContainer = new ItemContainer(slot.Item.BackpackSlots + 1);
            }

            this.player.AddStats(slot.Item.TotalStats, world, updateCharacter: false);

            if (equipslot == EquipSlots.Mount)
            {
                this.player.Mounted = true;
                this.ApplyMountBuff(slot.Item, world);
            }
            else if (slot.Item.SpellEffect is not null)
            {
                Buff buff = new Buff();
                buff.Caster = this.player;
                buff.Target = this.player;
                buff.ItemBuff = true;
                buff.SpellEffect = slot.Item.SpellEffect;

                this.player.AddBuff(buff, world, true, updateCharacter: false);
            }

            this.SendEquippedSlot(equipslot, world);
            string updateCharacter = P.UpdateCharacter(this.player);
            world.Send(this.player, updateCharacter);
            world.Send(this.player, P.StatusInfo(this.player));
            world.Send(this.player, P.WeaponSpeed(this.player));

            List<Player> range = this.player.Map.GetPlayersInRange(this.player);
            foreach (var p in range)
            {
                world.Send(p, updateCharacter);
            }

            if (slot.Item.IsBindOnEquip)
            {
                slot.Item.IsBound = true;
            }

            return true;
        }

        /// <summary>
        /// Unequip any items that conflict with the given item before it can be equipped.
        /// E.g. a 2H weapon requires the shield slot to be free, and a shield requires
        /// the weapon slot to not hold a 2H weapon.
        /// Returns false if a conflicting item could not be unequipped.
        /// </summary>
        private EquipSlots? FindEquippedGroupSlot(Item item)
        {
            string? group = item.Template.EquipGroup;
            if (group is null) return null;
            for (int i = 0; i < this.equipped.Length; i++)
            {
                if (this.equipped[i]?.Item.Template.EquipGroup == group)
                    return (EquipSlots)i;
            }
            return null;
        }

        private bool UnequipConflictingSlots(Item item, GameWorld world)
        {
            // Equipping a 2H weapon requires the shield slot to be empty.
            if (item.Slot == ItemTemplate.ItemSlots.TwoHanded)
            {
                if (this.GetEquippedSlot(EquipSlots.Shield) is not null)
                {
                    if (!this.UnequipCore(EquipSlots.Shield, world))
                        return false;
                }
            }
            // Equipping a shield requires the weapon slot to not hold a 2H weapon.
            else if (item.Slot == ItemTemplate.ItemSlots.Shield)
            {
                ItemSlot? weapon = this.GetEquippedSlot(EquipSlots.Weapon);
                if (weapon is not null && weapon.Item.Slot == ItemTemplate.ItemSlots.TwoHanded)
                {
                    if (!this.UnequipCore(EquipSlots.Weapon, world))
                        return false;
                }
            }

            return true;
        }

        /**
         * UseConsumable, use consumable item
         *
         * Potions, teleports, kegs
         *
         */
        public void UseConsumable(Item item, GameWorld world)
        {
            foreach (var b in this.player.Buffs)
            {
                if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun)
                {
                    // stunned battletext
                    world.Send(this.player, P.BattleTextStunned(this.player));
                    return;
                }
            }

            foreach (var window in this.player.Windows)
            {
                if (window.Type == Window.WindowTypes.Vendor)
                {
                    world.Send(this.player, P.Notice(NoticeType.Info, "You can't use items while with a vendor."));
                    return;
                }
            }

            if (item.SpellEffect?.EffectType == SpellEffect.EffectTypes.PetTame
                && this.player.Pets.Count >= this.player.MaxPets(world.Settings))
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You have reached the maximum amount of pets. Use /pets to release one."));
                return;
            }

            bool remove = true;

            if (item.SpellEffect is not null && world.Random.Next(1, 100001) <= Utils.ExactProduct(item.SpellEffectChance, 1000))
            {
                item.SpellEffect.Cast(this.player, this.player, world);
            }

            if (item.Script is not null)
            {
                try
                {
                    remove = item.Script?.Object.OnUseConsumableEvent(player, item, world) ?? true;
                }
                catch (Exception e)
                {
                    // fail-closed: a broken script must not consume the player's item
                    remove = false;
                    log.Error(e, "Item OnUseConsumableEvent {0} ({1}) player {2} ({3}) Exception; item kept",
                        item.Name, item.TemplateID, player.Name, player.LoginID);
                }
            }

            if (remove)
            {
                this.RemoveItem(item, 1, world);
            }
        }

        /**
         * RemoveItem, removes number items from inventory
         *
         * Returns ItemSlot with the item and stack
         *
         */
        public ItemSlot? RemoveItem(Item item, long number, GameWorld world)
        {
            ItemSlot? slot;

            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                slot = this.inventory[i];

                if (slot is null) continue;
                if (slot.Item != item) continue;
                // Return null since Item objects are unique, so the item has to be this one
                // But the stack isn't big enough so something is wrong here
                if (slot.Stack < number) return null;

                if (slot.Stack == number)
                {
                    this.inventory[i] = null;
                    this.SendSlot(i, world);
                    this.RefreshQuestIcons(world);
                    return slot;
                }
                else
                {
                    slot.Stack -= number;
                    this.SendSlot(i, world);

                    ItemSlot removed = new ItemSlot();
                    removed.Item = item.CloneWithoutId();
                    world.ItemHandler.AddAndAssignId(removed.Item, world);
                    removed.Stack = number;

                    this.RefreshQuestIcons(world);
                    return removed;
                }
            }

            return null;
        }

        /// <summary>
        /// Removes number of templateId items from inventory
        /// </summary>
        /// <param name="templateId"></param>
        /// <param name="number"></param>
        /// <param name="world"></param>
        /// <returns></returns>
        public void RemoveItem(int templateId, long number, GameWorld world)
        {
            ItemSlot? slot;

            bool removed = false;
            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                slot = this.inventory[i];

                if (slot is null) continue;
                if (slot.Item.TemplateID != templateId) continue;
                removed = true;

                if (slot.Stack == number)
                {
                    this.inventory[i] = null;
                    this.SendSlot(i, world);
                    return;
                }
                else if (slot.Stack > number)
                {
                    slot.Stack -= number;
                    this.SendSlot(i, world);
                    return;
                }
                else
                {
                    this.inventory[i] = null;
                    this.SendSlot(i, world);
                    number -= slot.Stack;
                }
            }

            if (removed) this.RefreshQuestIcons(world);
        }

        public bool TryConsumeItem(Item item, long count, GameWorld world)
        {
            if (count <= 0) return false;

            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                var slot = this.inventory[i];
                if (slot is null) continue;
                if (slot.Item == item && slot.Stack >= count)
                {
                    this.RemoveItem(item, count, world);
                    return true;
                }
            }

            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                var slot = this.inventory[i];
                if (slot is null) continue;
                if (slot.Item.TemplateID == item.TemplateID && slot.Stack >= count)
                {
                    this.RemoveItem(slot.Item, count, world);
                    return true;
                }
            }

            return false;
        }

        /**
         * Unequip, unequips equipped item at equip slot
         *
         * Returns true if item could successfully be unequipped
         *
         */
        public bool Unequip(EquipSlots equipslot, GameWorld world)
        {
            bool result = this.UnequipCore(equipslot, world);
            this.FlushEquipEvents(world);
            return result;
        }

        private bool UnequipCore(EquipSlots equipslot, GameWorld world)
        {
            if (equipslot == EquipSlots.Backpack && !this.HasBackpackSlot) return true;
            ItemSlot? slot = this.GetEquippedSlot(equipslot);
            // maybe log something bad, i don't think this should happen
            if (slot is null) return true;

            if (equipslot == EquipSlots.Backpack && this.BackpackHasItems)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "Empty your backpack first."));
                return false;
            }

            bool added = false;
            this.SuppressQuestIconRefresh(world, () => added = this.AddItem(slot.Item, slot.Stack, world));
            if (!added) return false;

            this.equipped[(int)equipslot] = null;
            this.pendingEquipEvents.Add((slot.Item, false));
            this.player.RemoveStats(slot.Item.TotalStats, world);

            if (equipslot == EquipSlots.Backpack)
            {
                BackpackWindow.CloseFor(this.player, world);
                this.backpackContainer = new ItemContainer(1);
            }

            if (equipslot == EquipSlots.Mount)
            {
                this.player.Mounted = false;
                this.RemoveMountBuff(slot.Item, world);
            }
            else if (slot.Item.SpellEffect is not null)
            {
                Buff? remove = null;
                foreach (var buff in this.player.Buffs)
                {
                    if (buff.ItemBuff && buff.SpellEffect == slot.Item.SpellEffect)
                    {
                        remove = buff;
                        break;
                    }
                }

                if (remove is not null)
                {
                    this.player.RemoveBuff(remove, world, refreshbar: true);
                }
                else
                {
                    log.Warn("player {0} ({1}): no buff to remove while unequipping slot {2}",
                        this.player.Name, this.player.LoginID, equipslot);
                }
            }

            this.SendEquippedSlot(equipslot, world);
            string updateCharacter = P.UpdateCharacter(this.player);
            world.Send(this.player, updateCharacter);
            world.Send(this.player, P.StatusInfo(this.player));

            List<Player> range = this.player.Map.GetPlayersInRange(this.player);
            foreach (var p in range)
            {
                world.Send(p, updateCharacter);
            }

            this.RefreshQuestIcons(world);
            return true;
        }

        private void FlushEquipEvents(GameWorld world)
        {
            if (this.pendingEquipEvents.Count == 0) return;

            CharacterLights.RefreshEquipment(this.player, world);
            this.player.Particles.Refresh(world);
            var pending = this.pendingEquipEvents;
            this.pendingEquipEvents = new();

            foreach (var (item, equipped) in pending)
            {
                try
                {
                    if (equipped)
                        item.Script?.Object.OnEquipEvent(this.player, item, world);
                    else
                        item.Script?.Object.OnUnequipEvent(this.player, item, world);
                }
                catch (Exception e)
                {
                    log.Error(e, "Item {0} {1} ({2}) player {3} ({4}) Exception",
                        equipped ? "OnEquipEvent" : "OnUnequipEvent",
                        item.Name, item.TemplateID, this.player.Name, this.player.LoginID);
                }
            }
        }

        /**
         * Unequip, unequips equipped item at slot id
         *
         * Note: Assumes slot id is valid
         *
         * Returns true if item could successfully be unequipped
         *
         */
        public bool Unequip(int id, GameWorld world)
        {
            // id is inv size + id + 1, so get rid of inv + 1
            id -= this.settings.InventorySize;
            id -= 1;

            return this.Unequip((EquipSlots)id, world);
        }

        /**
         * ItemSlotToEquipSlot, returns the slot id for equipment
         *
         * Note: ItemSlot refers to the ItemTemplate.ItemSlots enum, not the ItemSlot class,
         * should probably name it better but it'll do
         *
         */
        public EquipSlots ItemSlotToEquipSlot(ItemTemplate.ItemSlots slot)
        {
            switch (slot)
            {
                case ItemTemplate.ItemSlots.Belt:
                    return EquipSlots.Belt;

                case ItemTemplate.ItemSlots.Chest:
                    return EquipSlots.Chest;

                case ItemTemplate.ItemSlots.Cloak:
                    return EquipSlots.Cloak;

                case ItemTemplate.ItemSlots.Gloves:
                    return EquipSlots.Gloves;

                case ItemTemplate.ItemSlots.Helmet:
                    return EquipSlots.Head;

                case ItemTemplate.ItemSlots.Necklace:
                    return EquipSlots.Necklace;

                case ItemTemplate.ItemSlots.OneHanded:
                    return EquipSlots.Weapon;

                case ItemTemplate.ItemSlots.Pants:
                    return EquipSlots.Legs;

                case ItemTemplate.ItemSlots.Pauldrons:
                    return EquipSlots.Pauldrons;

                case ItemTemplate.ItemSlots.Ring:
                    if (this.GetEquippedSlot(EquipSlots.Ring2) is null)
                        return EquipSlots.Ring2;
                    else
                        return EquipSlots.Ring1;

                case ItemTemplate.ItemSlots.Shield:
                    return EquipSlots.Shield;

                case ItemTemplate.ItemSlots.Shoes:
                    return EquipSlots.Feet;

                case ItemTemplate.ItemSlots.TwoHanded:
                    return EquipSlots.Weapon;

                case ItemTemplate.ItemSlots.Mount:
                    return EquipSlots.Mount;

                case ItemTemplate.ItemSlots.Backpack:
                    return EquipSlots.Backpack;

                default:
                    return 0;

            }
        }

        /**
         * GetEquippedSlot, returns the equipped item at the specified slot
         *
         */
        public ItemSlot? GetEquippedSlot(EquipSlots slot)
        {
            return this.equipped[(int)slot];
        }

        /**
         * GetEquippedSlot, returns equipped slot i
         *
         * Note: inventory size is subtracted from i to get it into equipped array range
         * since i as sent from the client is inventorysize + i
         *
         */
        public ItemSlot? GetEquippedSlot(int i)
        {
            if (i > this.settings.InventorySize &&
                i <= this.settings.InventorySize + this.settings.EquippedSize + 1)
            {
                return this.equipped[i - this.settings.InventorySize - 1];
            }

            log.Warn("player {0} ({1}): bad equipped slot id {2}", this.player.Name, this.player.LoginID, i);
            return null;
        }

        public bool HidesOtherSlots =>
            this.equipped.Any(slot => slot is not null && slot.Item.Template.HidesOtherSlots);

        public int DisplayedHairID => this.HidesOtherSlots ? 0 : this.player.HairID;

        /**
         * EquippedDisplay, returns equipped items display for use in MKC and CHP
         *
         * Note: keeps extra , on end
         *
         */
        public string EquippedDisplay()
        {
            string e = "";
            EquipSlots[] slots = new EquipSlots[]{EquipSlots.Chest, EquipSlots.Head,
                EquipSlots.Legs, EquipSlots.Feet, EquipSlots.Shield, EquipSlots.Weapon};
            bool hideOthers = this.HidesOtherSlots;
            ItemSlot? item;
            foreach (var eq in slots)
            {
                item = this.GetEquippedSlot(eq);
                if (item is not null && (!hideOthers || item.Item.Template.HidesOtherSlots))
                {
                    if (item.Item.GraphicA == 0)
                    {
                        e += item.Item.GraphicEquipped + ",*,";
                    }
                    else
                    {
                        e += item.Item.GraphicEquipped + "," +
                             item.Item.GraphicR + "," +
                             item.Item.GraphicG + "," +
                             item.Item.GraphicB + "," +
                             item.Item.GraphicA + ",";
                    }
                }
                else
                {
                    e += "0,*,";
                }
            }

            return e;
        }

        /**
         * MountDisplay, returns mount display for use in MKC and CHP
         *
         */
        public string MountDisplay()
        {
            string e = "";
            ItemSlot? item = this.player.Mounted ? this.GetEquippedSlot(EquipSlots.Mount) : null;
            if (item is not null)
            {
                if (item.Item.GraphicA == 0)
                {
                    e += item.Item.GraphicEquipped + ",*";
                }
                else
                {
                    e += item.Item.GraphicEquipped + "," +
                            item.Item.GraphicR + "," +
                            item.Item.GraphicG + "," +
                            item.Item.GraphicB + "," +
                            item.Item.GraphicA;
                }
            }
            else
            {
                e += "0,*";
            }

            return e;
        }

        public void ApplyMountBuff(Item item, GameWorld world)
        {
            if (item.SpellEffect is null) return;

            Buff buff = new Buff();
            buff.Caster = this.player;
            buff.Target = this.player;
            buff.ItemBuff = true;
            buff.SpellEffect = item.SpellEffect;

            this.player.AddBuff(buff, world, true, updateCharacter: false);
        }

        public void RemoveMountBuff(Item item, GameWorld world, bool refreshbar = true)
        {
            if (item.SpellEffect is null) return;

            Buff? remove = null;
            foreach (var buff in this.player.Buffs)
            {
                if (buff.ItemBuff && buff.SpellEffect == item.SpellEffect)
                {
                    remove = buff;
                    break;
                }
            }

            if (remove is not null)
                this.player.RemoveBuff(remove, world, refreshbar, updateCharacter: false);
        }

        /**
         * SendEquippedSlot, sends info about equipped slot to player
         *
         */
        public void SendEquippedSlot(EquipSlots equipslot, GameWorld world)
        {
            if (this.player.State >= Player.States.LoadingMap)
            {
                ItemSlot? slot = this.equipped[(int)equipslot];
                if (slot is not null)
                {
                    world.Send(this.player, P.EquipSlot(slot.Item, world, (int)equipslot, slot.Stack));
                }
                else
                {
                    world.Send(this.player, P.ClearEquipSlot((int)equipslot));
                }
            }
        }

        /**
         * HasItem, returns true if inventory has templateid somewhere
         *
         */
        public bool HasItem(int templateid)
        {
            foreach (var slot in this.inventory)
            {
                if (slot is not null && slot.Item.Template.ID == templateid) return true;
            }
            foreach (var slot in this.equipped)
            {
                if (slot is not null && slot.Item.Template.ID == templateid) return true;
            }
            foreach (var slot in this.combineContainer)
            {
                if (slot is not null && slot.Item.Template.ID == templateid) return true;
            }
            foreach (var slot in this.backpackContainer)
            {
                if (slot is not null && slot.Item.Template.ID == templateid) return true;
            }

            return false;
        }

        /// <summary>
        /// Returns true if inventory (only inventory, no combine bag/equipped) has at least number of templateid items
        /// </summary>
        /// <param name="templateid"></param>
        /// <param name="numberOf"></param>
        /// <returns></returns>
        public bool HasItem(int templateid, long numberOf)
        {
            long count = 0;
            foreach (var slot in this.inventory)
            {
                if (slot is not null && slot.Item.Template.ID == templateid && !slot.Item.Custom)
                {
                    count += slot.Stack;

                    if (count >= numberOf)
                        return true;
                }
            }

            return false;
        }

        public long GetItemCount(int templateid)
        {
            long count = 0;
            foreach (var slot in this.inventory)
            {
                if (slot is not null && slot.Item.Template.ID == templateid && !slot.Item.Custom)
                    count += slot.Stack;
            }

            return count;
        }

        public bool HasItemFamily(int baseTemplateId, int minimumDimension)
        {
            foreach (var slot in this.inventory)
            {
                if (slot is not null && MatchesFamily(slot, baseTemplateId, minimumDimension)) return true;
            }
            foreach (var slot in this.equipped)
            {
                if (slot is not null && MatchesFamily(slot, baseTemplateId, minimumDimension)) return true;
            }
            foreach (var slot in this.combineContainer)
            {
                if (slot is not null && MatchesFamily(slot, baseTemplateId, minimumDimension)) return true;
            }
            foreach (var slot in this.backpackContainer)
            {
                if (slot is not null && MatchesFamily(slot, baseTemplateId, minimumDimension)) return true;
            }

            return false;
        }

        public long GetInventoryItemFamilyCount(int baseTemplateId)
        {
            long count = 0;
            foreach (var slot in this.inventory)
            {
                if (slot is not null && !slot.Item.Custom && slot.Item.Template.BaseTemplateID == baseTemplateId)
                    count += slot.Stack;
            }

            return count;
        }

        // Fails closed with no mutation when the family is short; does not refresh quest icons
        // because the quest completion workflow owns the single final refresh.
        public bool TryRemoveInventoryItemFamily(int baseTemplateId, long numberOf, GameWorld world)
        {
            if (numberOf <= 0) return true;

            var candidates = new List<(ItemSlot Slot, int Index)>();
            for (int i = 1; i <= this.settings.InventorySize; i++)
            {
                var slot = this.inventory[i];
                if (slot is null || slot.Item.Custom) continue;
                if (slot.Item.Template.BaseTemplateID != baseTemplateId) continue;
                candidates.Add((slot, i));
            }

            candidates.Sort((a, b) =>
            {
                int byDimension = a.Slot.Item.Template.Dimension.CompareTo(b.Slot.Item.Template.Dimension);
                return byDimension != 0 ? byDimension : a.Index.CompareTo(b.Index);
            });

            long total = 0;
            foreach (var (slot, _) in candidates)
                total += slot.Stack;

            if (total < numberOf) return false;

            long remaining = numberOf;
            foreach (var (slot, index) in candidates)
            {
                if (remaining == 0) break;

                if (slot.Stack <= remaining)
                {
                    this.inventory[index] = null;
                    remaining -= slot.Stack;
                }
                else
                {
                    slot.Stack -= remaining;
                    remaining = 0;
                }

                this.SendSlot(index, world);
            }

            return true;
        }

        private static bool MatchesFamily(ItemSlot slot, int baseTemplateId, int minimumDimension)
        {
            return slot.Item.Template.BaseTemplateID == baseTemplateId
                && slot.Item.Template.Dimension >= minimumDimension;
        }

        /**
         * GetWeaponDamage, returns currently equipped weapons damage
         *
         * Or 1 if no weapon
         *
         */
        public long GetWeaponDamage()
        {
            ItemSlot? weapon = this.GetEquippedSlot(EquipSlots.Weapon);
            if (weapon is null) return 1;
            return weapon.Item.TotalWeaponDamage;
        }

        /**
         * GetWeaponDelay, returns currently equipped weapons delay
         *
         * Or 10 if no weapon
         *
         */
        public int GetWeaponDelay()
        {
            ItemSlot? weapon = this.GetEquippedSlot(EquipSlots.Weapon);
            if (weapon is null) return 10;
            return weapon.Item.WeaponDelay;
        }

        /**
         * Save, saves to database
         *
         */
        public void Save(GameWorld world)
        {
            world.Database.Enqueue(this.BuildSave());
        }

        /**
         * BuildSave, snapshots state and returns the work to persist it
         *
         * Returned rather than enqueued so a full player save can run every part inside
         * one transaction. Serialization happens here, on the game thread, so later
         * mutations do not race the DB thread.
         *
         */
        public Action<SQLiteConnection> BuildSave()
        {
            int playerId = this.player.PlayerID;
            string inventoryJson = JsonHelper.Serialize(inventory);
            string equippedJson = JsonHelper.Serialize(equipped);
            string combineJson = JsonHelper.Serialize(combineContainer);
            string backpackJson = this.preservedBackpackJson ?? JsonHelper.Serialize(backpackContainer);

            return conn =>
            {
                using (var saveInventoryCommand = conn.CreateCommand())
                {
                    saveInventoryCommand.CommandText =
                        @"INSERT INTO inventory (player_id, serialized_data) VALUES (@player_id, @serialized_data)
                          ON CONFLICT(player_id) DO UPDATE SET serialized_data=@serialized_data WHERE player_id=@player_id;";
                    saveInventoryCommand.Parameters.Add(new SQLiteParameter("@player_id", DbType.Int32) { Value = playerId });
                    saveInventoryCommand.Parameters.Add(new SQLiteParameter("@serialized_data", DbType.String) { Value = inventoryJson });
                    saveInventoryCommand.ExecuteNonQuery();
                }

                using (var saveEquippedCommand = conn.CreateCommand())
                {
                    saveEquippedCommand.CommandText =
                        @"INSERT INTO equipped (player_id, serialized_data) VALUES (@player_id, @serialized_data)
                          ON CONFLICT(player_id) DO UPDATE SET serialized_data=@serialized_data WHERE player_id=@player_id;";
                    saveEquippedCommand.Parameters.Add(new SQLiteParameter("@player_id", DbType.Int32) { Value = playerId });
                    saveEquippedCommand.Parameters.Add(new SQLiteParameter("@serialized_data", DbType.String) { Value = equippedJson });
                    saveEquippedCommand.ExecuteNonQuery();
                }

                using var saveCombineBagCommand = conn.CreateCommand();
                saveCombineBagCommand.CommandText =
                    @"INSERT INTO combinebag (player_id, serialized_data) VALUES (@player_id, @serialized_data)
                      ON CONFLICT(player_id) DO UPDATE SET serialized_data=@serialized_data WHERE player_id=@player_id;";
                saveCombineBagCommand.Parameters.Add(new SQLiteParameter("@player_id", DbType.Int32) { Value = playerId });
                saveCombineBagCommand.Parameters.Add(new SQLiteParameter("@serialized_data", DbType.String) { Value = combineJson });
                saveCombineBagCommand.ExecuteNonQuery();

                using var saveBackpackCommand = conn.CreateCommand();
                saveBackpackCommand.CommandText = "UPDATE players SET backpack=@backpack WHERE player_id=@player_id";
                saveBackpackCommand.Parameters.Add(new SQLiteParameter("@backpack", DbType.String) { Value = backpackJson });
                saveBackpackCommand.Parameters.Add(new SQLiteParameter("@player_id", DbType.Int32) { Value = playerId });
                saveBackpackCommand.ExecuteNonQuery();
            };
        }

        /**
         * Load, loads from database
         *
         */
        public void Load(GameWorld world)
        {
            int playerId = this.player.PlayerID;
            world.Database.Execute(conn =>
            {
                this.inventory = this.LoadSlots(conn, playerId, "inventory", this.settings.InventorySize + 1);
                for (int i = 0; i < this.inventory.Length; i++)
                {
                    ItemSlot? invSlot = this.inventory[i];
                    if (invSlot is null) continue;

                    if (invSlot.Item is null)
                    {
                        log.Error("player {0}: slot with null item discarded", playerId);
                        this.inventory[i] = null;
                        continue;
                    }

                    ItemTemplate? template = world.ItemHandler.GetTemplate(invSlot.Item.TemplateID);
                    if (template is null)
                    {
                        log.Error("player {0}: item template {1} not found; slot discarded", playerId, invSlot.Item.TemplateID);
                        this.inventory[i] = null;
                        continue;
                    }

                    world.ItemHandler.AddItem(invSlot.Item, world);
                    invSlot.Item.Template = template;
                    invSlot.Item.RefreshStats(world.Settings);
                }

                this.equipped = this.LoadSlots(conn, playerId, "equipped", this.settings.EquippedSize + 1);
                bool backpackDiscarded = false;
                for (int i = 0; i < this.equipped.Length; i++)
                {
                    ItemSlot? equipSlot = this.equipped[i];
                    if (equipSlot is null) continue;

                    if (equipSlot.Item is null)
                    {
                        log.Error("player {0}: slot with null item discarded", playerId);
                        this.equipped[i] = null;
                        if (i == (int)EquipSlots.Backpack) backpackDiscarded = true;
                        continue;
                    }

                    ItemTemplate? template = world.ItemHandler.GetTemplate(equipSlot.Item.TemplateID);
                    if (template is null)
                    {
                        log.Error("player {0}: item template {1} not found; slot discarded", playerId, equipSlot.Item.TemplateID);
                        this.equipped[i] = null;
                        if (i == (int)EquipSlots.Backpack) backpackDiscarded = true;
                        continue;
                    }

                    world.ItemHandler.AddItem(equipSlot.Item, world);
                    equipSlot.Item.Template = template;
                    equipSlot.Item.RefreshStats(world.Settings);

                    this.player.AddStats(equipSlot.Item.TotalStats, world);
                    // Login is always dismounted, so the mount's item buff is not restored here.
                    if (i != (int)EquipSlots.Mount && equipSlot.Item.SpellEffect is not null)
                    {
                        Buff buff = new Buff();
                        buff.Caster = this.player;
                        buff.Target = this.player;
                        buff.ItemBuff = true;
                        buff.SpellEffect = equipSlot.Item.SpellEffect;

                        this.player.AddBuff(buff, world, false);
                    }
                }

                CharacterLights.RefreshEquipment(this.player, null);
                this.player.Particles.Refresh(null);

                string? backpackRaw = null;
                using (var backpackQuery = conn.CreateCommand())
                {
                    backpackQuery.CommandText = "SELECT backpack FROM players WHERE player_id=" + playerId;
                    backpackRaw = Convert.ToString(backpackQuery.ExecuteScalar());
                }

                ItemSlot?[]? backpackSlots = null;
                if (!string.IsNullOrEmpty(backpackRaw))
                {
                    try
                    {
                        backpackSlots = JsonHelper.Deserialize<ItemSlot?[]>(backpackRaw);
                    }
                    catch (JsonException e)
                    {
                        log.Error("player {0}: backpack blob is corrupt; starting empty", playerId, e);
                    }
                }
                bool backpackHasItems = backpackSlots is not null && backpackSlots.Any(slot => slot is not null);

                if (!this.HasBackpackSlot)
                {
                    if (backpackHasItems)
                        log.Error("player {0}: backpack contents without a backpack slot; contents ignored: {1}", playerId, backpackRaw);
                }
                else if (backpackDiscarded && backpackHasItems)
                {
                    this.preservedBackpackJson = backpackRaw;
                    log.Error("player {0}: backpack contents preserved, backpack item could not be loaded", playerId);
                }
                else
                {
                    ItemSlot? backpackSlot = this.GetEquippedSlot(EquipSlots.Backpack);
                    if (backpackSlot is not null)
                    {
                        if (backpackSlot.Item.Template.Slot != ItemTemplate.ItemSlots.Backpack)
                            log.Warn("player {0}: item template {1} in the backpack slot is not a backpack", playerId, backpackSlot.Item.TemplateID);
                        backpackSlot.Item.RefreshBackpackDescription();
                        this.backpackContainer = new ItemContainer(backpackSlot.Item.BackpackSlots + 1);
                        for (int i = 0; backpackSlots is not null && i < backpackSlots.Length && i < this.backpackContainer.MaxSlots; i++)
                        {
                            ItemSlot? slot = backpackSlots[i];
                            if (slot is null) continue;
                            if (this.TryResolveLoadedSlot(slot, playerId, world))
                                this.backpackContainer.SetSlot(i, slot);
                        }
                        if (backpackSlots is not null && backpackSlots.Length > this.backpackContainer.MaxSlots)
                            log.Warn("player {0}: backpack blob has {1} slots, container holds {2}; excess discarded", playerId, backpackSlots.Length, this.backpackContainer.MaxSlots);
                    }
                    else if (backpackHasItems)
                    {
                        foreach (var slot in backpackSlots!)
                        {
                            if (slot is null) continue;
                            log.Error("player {0}: backpack item without an equipped backpack discarded (template {1}, name {2}, stack {3}): {4}",
                                playerId, slot.Item?.TemplateID ?? 0, slot.Item?.Name, slot.Stack, JsonHelper.Serialize(slot));
                        }
                    }
                }

                var combineSlots = this.LoadSlots(conn, playerId, "combinebag", this.settings.CombineBagSize + 1);
                for (int i = 0; i < combineSlots.Length; i++)
                {
                    var combineSlot = combineSlots[i];
                    if (combineSlot is null) continue;

                    if (this.TryResolveLoadedSlot(combineSlot, playerId, world))
                        this.combineContainer.SetSlot(i, combineSlot);
                }
            });
        }

        private bool TryResolveLoadedSlot(ItemSlot slot, int playerId, GameWorld world)
        {
            if (slot.Item is null)
            {
                log.Error("player {0}: slot with null item discarded", playerId);
                return false;
            }

            ItemTemplate? template = world.ItemHandler.GetTemplate(slot.Item.TemplateID);
            if (template is null)
            {
                log.Error("player {0}: item template {1} not found; slot discarded", playerId, slot.Item.TemplateID);
                return false;
            }

            world.ItemHandler.AddItem(slot.Item, world);
            slot.Item.Template = template;
            slot.Item.RefreshStats(world.Settings);
            return true;
        }

        private ItemSlot?[] LoadSlots(SQLiteConnection conn, int playerId, string table, int size)
        {
            using var query = conn.CreateCommand();
            query.CommandText = "SELECT serialized_data FROM " + table + " WHERE player_id=" + playerId;
            string? raw = Convert.ToString(query.ExecuteScalar());
            ItemSlot?[]? data = null;
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    data = JsonHelper.Deserialize<ItemSlot?[]>(raw);
                }
                catch (JsonException e)
                {
                    log.Error("player {0}: {1} blob is corrupt; starting empty", playerId, table, e);
                }
            }

            if (data is null)
            {
                log.Warn("player {0}: no {1} row; starting empty", playerId, table);
                return new ItemSlot[size];
            }

            var normalized = new ItemSlot?[size];
            for (int i = 0; i < Math.Min(data.Length, size); i++)
                normalized[i] = data[i];
            if (data.Length > size)
                log.Warn("player {0}: {1} blob has {2} slots, expected {3}; excess discarded", playerId, table, data.Length, size);
            return normalized;
        }

        /**
         * Combine, combines whatever is in combine bag if possible
         *
         */
        public void Combine(Window combineBagWindow, GameWorld world)
        {
            // Recipe specificity is chosen on the aggregate base-ID hash before any
            // dimension search, matching Abyss: one craft consumes one complete dimension.
            Combination? match = world.CombinationHandler.GetMatch(BuildAggregateCombineHash());
            if (match is null)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "Couldn't combine items."));
                return;
            }

            int dimension = FindCompleteCombineDimension(match);
            if (dimension < 0)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "Not enough items in the same dimension to create " +
                    match.Name + "."));
                return;
            }

            if (match.MinLevel > this.player.Level)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You need to be level " + match.MinLevel + " to create " +
                    match.Name + "."));
                return;
            }
            else if (match.MaxLevel > 0 && match.MaxLevel < this.player.Level)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You need to be less than level " + match.MaxLevel + " to create " +
                    match.Name + "."));
                return;
            }
            else if (match.MinExperience > this.player.Experience + this.player.ExperienceSold)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You need " + match.MinExperience + " experience to create " +
                    match.Name + "."));
                return;
            }
            else if (match.MaxExperience > 0 &&
                match.MaxExperience < this.player.Experience + this.player.ExperienceSold)
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You need less than " + match.MaxExperience +
                    " experience to create " + match.Name + "."));
                return;
            }
            else if (!this.player.Class.CanUse(match.ClassRestrictions))
            {
                world.Send(this.player, P.Notice(NoticeType.Info, "You are the wrong class to create " + match.Name + "."));
                return;
            }


            List<int> freeslots = [];
            var newcombine = new ItemContainer(this.settings.CombineBagSize + 1);

            Dictionary<int, int> reqhash = [];
            foreach (KeyValuePair<int, int> req in match.RequiredHash)
            {
                reqhash[req.Key] = req.Value;
            }
            Item item;
            long slotcount;
            for (int i = 1; i < this.combineContainer.MaxSlots; i++)
            {
                var slot = this.combineContainer.GetSlot(i);
                if (slot is null)
                {
                    freeslots.Add(i);
                    continue;
                }
                item = slot.Item;
                slotcount = slot.Stack;
                // Only slots of the selected dimension feed the recipe; other dimensions
                // and surplus pass through untouched. Requirements are base IDs, so a
                // variant slot supplies its base ingredient.
                if (item.Template.Dimension == dimension &&
                    reqhash.TryGetValue(item.Template.BaseTemplateID, out int required) &&
                    required > 0)
                {
                    // Lower the outstanding requirement by what this slot supplies. This
                    // can go negative, which just means the requirement is now satisfied;
                    // FindCompleteCombineDimension has already guaranteed the dimension
                    // holds enough in total.
                    reqhash[item.Template.BaseTemplateID] = required - (int)slotcount;
                    // lower the amount in the stack/slot by how many we actually needed
                    slotcount -= required;
                }
                // if we still have some left over, add it back to combine bag
                if (slotcount > 0)
                {
                    var newSlot = new ItemSlot { Item = item, Stack = slotcount };
                    newcombine.SetSlot(i, newSlot);
                    // This slot holds the leftover, so it is not free: treating it as free
                    // overwrote and destroyed the leftover whenever the bag had no room
                    // elsewhere. A result may still stack onto the leftover.
                    freeslots.Remove(i);
                }
                else
                {
                    freeslots.Add(i);
                }
			}

            // A result that stacks goes onto a stack the bag already holds, so repeating a
            // recipe fills one slot instead of claiming a new one per craft. Everything is
            // staged before anything is registered or consumed, so a batch that does not fit
            // leaves the bag exactly as it was.
            List<(Item Item, bool OwnSlot)> results = [];
            foreach (var template in match.ResultItems)
            {
                // The result inherits the selected dimension when a variant of it was
                // generated; otherwise the authored dimension-0 template is used.
                var resultTemplate = world.ItemHandler.GetTemplateVariant(template.BaseTemplateID, dimension) ?? template;
                if (resultTemplate.IsLore && this.player.HasItem(resultTemplate.ID))
                {
                    world.Send(this.player, P.Notice(NoticeType.Info, "Already have LORE item " + resultTemplate.Name + "."));
                    return;
                }

                item = new Item();
                if (!item.LoadFromTemplate(resultTemplate))
                {
                    // Aborting, not skipping: a partial result set would leave the craft
                    // half-published, and everything below is still only staged.
                    log.Error("combine result item {0} failed to load; combine aborted", resultTemplate.ID);
                    return;
                }
                world.ItemHandler.RollTitleAndSurname(item, world);

                ItemSlot? stack = FindCombineStack(newcombine, item);
                if (stack is not null)
                {
                    stack.Stack++;
                    results.Add((item, false));
                }
                else if (freeslots.Count > 0)
                {
                    int index = freeslots[0];
                    freeslots.RemoveAt(0);

                    newcombine.SetSlot(index, new ItemSlot { Item = item, Stack = 1 });
                    results.Add((item, true));
                }
                else
                {
                    world.Send(this.player, P.Notice(NoticeType.Info, "Not enough free slots to create " + match.Name + "."));
                    return;
                }
            }

            foreach (var (result, ownSlot) in results)
            {
                // Only a result that keeps a slot of its own becomes a registered item; one
                // absorbed into a stack is that stack's item, like a merged pickup or the
                // /hairdye purchase, so it gets no ItemID, OnCreateEvent or bind stamp.
                if (ownSlot)
                {
                    world.ItemHandler.AddAndAssignId(result, world);
                    if (result.IsBindOnPickup) result.IsBound = true;
                }

                world.Send(this.player, P.Notice(NoticeType.Info, "Successfully created " + result.Name + "."));
            }

            for (int i = 1; i < this.combineContainer.MaxSlots; i++)
            {
                this.combineContainer.SetSlot(i, newcombine.GetSlot(i));
            }

            combineBagWindow.Refresh(player, world);
        }

        /// <summary>Bag slot holding the same item with room for one more, or null when the
        /// item does not stack or nothing in the bag can take it.</summary>
        private static ItemSlot? FindCombineStack(ItemContainer container, Item item)
        {
            var incoming = new ItemSlot { Item = item, Stack = 1 };

            for (int i = 1; i < container.MaxSlots; i++)
            {
                ItemSlot? slot = container.GetSlot(i);
                if (slot is null) continue;

                if (slot.CanStack(incoming)) return slot;
            }

            return null;
        }

        private Dictionary<int, long> BuildAggregateCombineHash()
        {
            // Count the actual quantity of each ingredient, not the number of slots it
            // occupies: the consumption loop works in stack quantities, so matching on
            // slot counts let a single slot satisfy a requirement for several items.
            Dictionary<int, long> hash = [];
            foreach (var slot in this.combineContainer)
            {
                if (slot is null || slot.Stack <= 0) continue;

                int baseId = slot.Item.Template.BaseTemplateID;
                hash[baseId] = hash.GetValueOrDefault(baseId) + slot.Stack;
            }

            return hash;
        }

        private Dictionary<int, long> BuildDimensionCombineHash(int dimension)
        {
            Dictionary<int, long> hash = [];
            foreach (var slot in this.combineContainer)
            {
                if (slot is null || slot.Stack <= 0) continue;
                if (slot.Item.Template.Dimension != dimension) continue;

                int baseId = slot.Item.Template.BaseTemplateID;
                hash[baseId] = hash.GetValueOrDefault(baseId) + slot.Stack;
            }

            return hash;
        }

        private int FindCompleteCombineDimension(Combination match)
        {
            List<int> dimensions = [];
            foreach (var slot in this.combineContainer)
            {
                if (slot is null) continue;

                int dimension = slot.Item.Template.Dimension;
                if (!dimensions.Contains(dimension)) dimensions.Add(dimension);
            }
            if (!dimensions.Contains(0)) dimensions.Add(0);
            dimensions.Sort();

            foreach (int dimension in dimensions)
            {
                Dictionary<int, long> hash = BuildDimensionCombineHash(dimension);
                bool complete = true;
                foreach (KeyValuePair<int, int> req in match.RequiredHash)
                {
                    if (hash.GetValueOrDefault(req.Key) < req.Value)
                    {
                        complete = false;
                        break;
                    }
                }
                if (complete) return dimension;
            }

            return -1;
        }
    }
}
