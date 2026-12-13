
namespace Goose
{
    public class GooseSettings
    {
        public string ServerVersion { get; set; } = null!;
        public string ServerType { get; set; } = null!;
        public string DatabaseName { get; set; } = null!;
        public string DataLinkId { get; set; } = null!;
        public string DataPath { get; set; } = null!;

        /// <summary>
        /// DataPath is relative to the server install dir (it ships with the binaries and is
        /// read-only at runtime). Absolute values are passed through unchanged.
        /// </summary>
        public string DataPathAbsolute =>
            string.IsNullOrEmpty(DataPath) || Path.IsPathRooted(DataPath)
                ? DataPath
                : Path.Combine(Paths.BaseDir, DataPath);
        public string ServerName { get; set; } = null!;
        public int StartingMapID { get; set; }
        public int StartingMapX { get; set; }
        public int StartingMapY { get; set; }
        public string StartingItems { get; set; } = null!;
        public int EquippedSize { get; set; }
        public int SpellbookSize { get; set; }
        public int StartingBodyState { get; set; }
        public int StartingBankPages { get; set; }
        public int BankSlotsPerPage { get; set; }
        public int CommunityChestPages { get; set; } = 3;


        public bool AutoCharacterCreation { get; set; }
        public string GameServerIP { get; set; } = null!;
        public int GameServerPort { get; set; }
        public int MaxPlayers { get; set; }
        public int BaseHaste { get; set; }
        public int BaseSpellDamage { get; set; }
        public int BaseSpellCrit { get; set; }
        public int BaseMeleeDamage { get; set; }
        public int BaseMeleeCrit { get; set; }
        public int BaseDamageReduction { get; set; }
        public double BaseHPPercentRegen { get; set; }
        public int BaseHPStaticRegen { get; set; }
        public double BaseMPPercentRegen { get; set; }
        public int BaseMPStaticRegen { get; set; }
        public double BaseSPPercentRegen { get; set; }
        public int BaseSPStaticRegen { get; set; }
        public double SpRespawnPercentage { get; set; }
        public int StartingHP { get; set; }
        public int StartingMP { get; set; }
        public int StartingSP { get; set; }
        public int StartingStrength { get; set; }
        public int StartingStamina { get; set; }
        public int StartingDexterity { get; set; }
        public int StartingIntelligence { get; set; }
        public int StartingAC { get; set; }
        public int StartingFireResist { get; set; }
        public int StartingWaterResist { get; set; }
        public int StartingAirResist { get; set; }
        public int StartingSpiritResist { get; set; }
        public int StartingEarthResist { get; set; }
        public int StartingGold { get; set; }
        public int StartingExperience { get; set; }
        public int StartingExperienceSold { get; set; }
        public int StartingLevel { get; set; }
        public int StartingClassID { get; set; }
        public int StartingGuildID { get; set; }
        public int StartingBodyID { get; set; }
        public int StartingFaceID { get; set; }
        public int StartingHairID { get; set; }
        public int StartingHairR { get; set; }
        public int StartingHairG { get; set; }
        public int StartingHairB { get; set; }
        public int StartingHairA { get; set; }
        public string MOTD { get; set; } = null!;
        public string StartingTitle { get; set; } = null!;
        public string StartingSurname { get; set; } = null!;
        public double RegenSpeed { get; set; }
        public int GoldItemID { get; set; }
        public int ExperienceIconSheet { get; set; }
        public int ExperienceIconId { get; set; }
        public int StaminaToHP { get; set; }
        public int IntelligenceToMP { get; set; }
        public double DamageModifier { get; set; }
        public double ExperienceModifier { get; set; }
        public int PlayerSavePeriod { get; set; }
        public int ItemProtectedTime { get; set; }
        public double SpellEffectPeriod { get; set; }
        public int VitaBuyAmount { get; set; }
        public int ManaBuyAmount { get; set; }
        public int IncreaseVitaBuyAmount { get; set; }
        public int IncreaseManaBuyAmount { get; set; }
        public long ExperienceCap { get; set; }
        public bool LockdownModeEnabled { get; set; }
        public int LogoutLagTime { get; set; }
        public int ReviveTimeout { get; set; } = 60;
        public int GuildCreationCost { get; set; }
        public string DefaultGuildMOTD { get; set; } = null!;
        public int GuildSavePeriod { get; set; }
        public int WorldSavePeriod { get; set; } = 300;
        public int LogSavePeriod { get; set; } = 600;
        public int RankUpdatePeriod { get; set; }
        public int MaxAC { get; set; }
        public double DamageReductionSoftCap { get; set; } = 0.5;
        public int DexterityPerDodgePercent { get; set; } = 20;
        public double MaxDodgeChance { get; set; } = 0.5;
        public int ExperienceModifierLimit { get; set; }
        public double DropRateModifier { get; set; }
        public bool SpeedhackDetectionEnabled { get; set; }
        public int ItemGroundExistTime { get; set; }
        public int ItemGroundSweepTime { get; set; }
        public int DefaultAetherThreshold { get; set; }
        public int DefaultToggleSettings { get; set; }
        public int NewCharactersPerDayPerIP { get; set; }

        /**
         * Connection and login abuse limits.
         *
         * These carry defaults rather than relying on the JSON, so an existing
         * GooseSettings.json without them stays protected instead of deserializing to
         * zero and disabling every limit.
         *
         * MaxConnections is a ceiling on accepted sockets, including ones that have not
         * logged in yet. MaxPlayers only bounds logged in players, so without this a
         * flood of idle connections was unbounded.
         */
        public int MaxConnections { get; set; } = 1000;
        public int MaxConnectionsPerIP { get; set; } = 8;
        public int PreLoginTimeoutSeconds { get; set; } = 30;
        public int LoginFailureLimit { get; set; } = 8;
        public int LoginFailureWindowSeconds { get; set; } = 300;
        public int LoginLockoutSeconds { get; set; } = 300;

        public int MaxNPCs { get; set; }
        public int PetVitaBuyAmount { get; set; }
        public int IncreasePetVitaBuyCost { get; set; }
        public int PetVitaCost { get; set; }
        public int PetDamageBuyAmount { get; set; }
        public int IncreasePetDamageBuyCost { get; set; }
        public int PetDamageCost { get; set; }
        public int PetCountLimit { get; set; }
        public int PetSlotsMax { get; set; } = 30;
        public int ActivePetLimit { get; set; } = 3;
        public int IdleTimeout { get; set; }
        public int PetIdleTimeout { get; set; } = 300;
        public int PetKillRewardWindow { get; set; } = 120;
        public int PlayerCountExperienceModifierInterval { get; set; }
        public double PlayerCountExperienceModifier { get; set; }
        public bool PlayerCountExperienceModifierEnabled { get; set; } = true;
        public int StartingMoveSpeed { get; set; }
        public int StartingBodyR { get; set; }
        public int StartingBodyG { get; set; }
        public int StartingBodyB { get; set; }
        public int StartingBodyA { get; set; }
        public int HairdyeCommandCost { get; set; }
        public int HairDyePotionId { get; set; }
        public int StylistChangeCost { get; set; } = 1000;
        public int StylistMaxHairID { get; set; } = 46;
        public int StylistMaxFaceID { get; set; } = 18;
        public int CustomTicketId { get; set; }
        public int RippedCustomTicketId { get; set; }
        public double RespawnTimeBackoff { get; set; }
        public double ChangeClassExperienceLossPercent { get; set; }
        public double ItemTitleChancePercent { get; set; }
        public double ItemSurnameChancePercent { get; set; }
        public int BuffBarVisibleSize { get; set; }
        public int VendorSlotSize { get; set; }
        public int InventorySize { get; set; }
        public int PartyWindowMax { get; set; }
        public int CombineBagSize { get; set; }
        public int NumberOfRanks { get; set; }
        public int ItemIDStartpoint { get; set; }
        public int QuestAvailableIconSheet { get; set; } = 30000;
        public int QuestAvailableIconGraphic { get; set; } = 1;
        public int QuestReadyIconSheet { get; set; } = 30000;
        public int QuestReadyIconGraphic { get; set; } = 2;
        public EnchantSettings Enchanting { get; set; } = new();

        // (0,0) means "no icon"; a sheet of 0 with a non-zero graphic is not a valid client reference.
        public static bool IsValidIconPair(int sheet, int graphic)
            => (sheet == 0 && graphic == 0) || (sheet > 0 && graphic >= 0);

        public void ValidateQuestIconSettings()
        {
            if (!IsValidIconPair(QuestAvailableIconSheet, QuestAvailableIconGraphic))
                throw new FatalStartupException(
                    "Invalid quest icon pair QuestAvailableIconSheet/QuestAvailableIconGraphic: (" +
                    QuestAvailableIconSheet + ", " + QuestAvailableIconGraphic + ")");
            if (!IsValidIconPair(QuestReadyIconSheet, QuestReadyIconGraphic))
                throw new FatalStartupException(
                    "Invalid quest icon pair QuestReadyIconSheet/QuestReadyIconGraphic: (" +
                    QuestReadyIconSheet + ", " + QuestReadyIconGraphic + ")");
        }
    }
}
