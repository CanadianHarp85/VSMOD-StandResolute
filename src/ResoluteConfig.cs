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

        // --- Rift bottle ---
        public float BottleReachBlocks = 5f;
    }
}
