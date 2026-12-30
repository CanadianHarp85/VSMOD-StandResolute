namespace StandResolute
{
    public class ResoluteConfig
    {
        // --- Resolute Storms ---
        public bool StormsEnabled = true;
        public float StormIntervalDaysMin = 20f;
        public float StormIntervalDaysMax = 40f;
        public float StormHoursMin = 3f;
        public float StormHoursMax = 4f;
        public float WarningDaysBefore = 0.35f;

        // --- Valkoyev spawning during storms ---
        public int MaxValkoyevPerPlayer = 4;
        public float SpawnIntervalSeconds = 10f;
        public int SpawnMinDistance = 12;
        public int SpawnMaxDistance = 36;
        public int SpawnDropHeight = 16;

        // --- Drifter changes during storms ---
        /// <summary>Chance a drifter killed during a Resolute Storm keeps each temporal gear it would drop (0.15 = 85% fewer gears).</summary>
        public float DrifterGearKeepChance = 0.15f;

        // --- Valkoyev drops ---
        public int TemporalGearsDropped = 1;
        public float GlowingBrickChance = 0.3f;
        public float EnlightenedGlassChance = 0.6f;
        public float WhiteClothChance = 0.35f;
        public float GearPieceDropChance = 0.05f;

        // --- Valkoyev behaviour ---
        public float HoverSecondsMin = 15f;
        public float HoverSecondsMax = 40f;
        public float WalkSecondsMin = 20f;
        public float WalkSecondsMax = 60f;
        public float HoverHeight = 2.6f;
        // Valkoyev leave after this many real minutes unless a player is within DespawnPlayerRange blocks.
        public float ValkoyevLifetimeMinutes = 8f;
        public float ValkoyevDespawnPlayerRange = 32f;

        // --- Rift bottle ---
        public float BottleReachBlocks = 5f;

        // --- Resolute Rifts (golden portals that open during Resolute Storms) ---
        public bool ResoluteRiftsEnabled = true;
        /// <summary>Most Resolute Rifts near one player (within 96 blocks).</summary>
        public int MaxResoluteRiftsPerPlayer = 1;
        /// <summary>Chance per spawn check (every SpawnIntervalSeconds) that a missing rift opens.</summary>
        public float ResoluteRiftSpawnChance = 0.35f;
        public int ResoluteRiftMinDistance = 14;
        public int ResoluteRiftMaxDistance = 40;
        /// <summary>Radius of a Resolute Rift's effects.</summary>
        public float ResoluteRiftRadius = 16f;
        /// <summary>Temporal stability gained per second near a rift (1 = full wheel).</summary>
        public float StabilityGainPerSecond = 0.02f;
        /// <summary>Seconds at full stability near a rift until the wheel is fully golden.</summary>
        public float GoldenFillSeconds = 120f;
        /// <summary>Seconds away from rifts until the gold fades completely.</summary>
        public float GoldenFadeSeconds = 600f;
        public float AnimalStareSeconds = 30f;
        public float AnimalStareCooldownSeconds = 60f;
        /// <summary>How long a hostile animal leaves players alone after coming near a rift.</summary>
        public float HostileCalmSeconds = 120f;
        public bool RiftsEncourageBreeding = true;
        /// <summary>An Unstable Beacon (Stability Spikes) placed this close to a Resolute Rift closes it.</summary>
        public float UnstableBeaconRange = 8f;
        /// <summary>A player holding an Unstable Beacon this close to a Resolute Rift closes it.</summary>
        public float UnstableBeaconHeldRange = 4f;

        // --- Valkoyev and the Thunderlord ---
        public bool ValkoyevStareAtThunderlord = true;
        /// <summary>Show the giant golden hand on the horizon when the stability wheel is fully golden.</summary>
        public bool GiantHandEnabled = true;
        /// <summary>The giant hand carries players out when a Resolute disc (RetroTale) throws them out.</summary>
        public bool GiantHandCarriesPlayers = true;
    }
}
