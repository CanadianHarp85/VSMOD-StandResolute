using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// Resolute Rifts: blue portals that open near players during Resolute Storms.
    /// Near one, temporal stability climbs, the stability gear slowly turns golden, the sky turns
    /// gold, animals stop and stare, hostile animals forget the player and wander off, and animals
    /// that can breed get ready to. An Unstable Beacon (Stability Spikes) closes them.
    /// </summary>
    public class ResoluteRiftSystem : ModSystem
    {
        public static readonly AssetLocation RiftCode = new AssetLocation("standresolute", "resoluterift");
        public static readonly AssetLocation SanzuCode = new AssetLocation("standresolute", "sanzurift");
        /// <summary>0..1: how golden the player's stability gear is.</summary>
        public const string GoldenAttr = "standresolute-golden";
        /// <summary>0..1: how close the player is to a Resolute Rift (drives the golden sky).</summary>
        public const string NearAttr = "standresolute-riftnear";

        class AnimalState
        {
            public long StareUntil, StareCooldownUntil, CalmUntil;
            public Vec3d StareAt;
            public bool Hooked;
            public double NextBreedCheck;
        }

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        ResoluteStormSystem storms;
        System.Func<BlockPos, bool> inPlayerRegion;
        readonly Dictionary<long, AnimalState> animals = new Dictionary<long, AnimalState>();
        float spawnAccum, beaconAccum;

        // client
        AmbientModifier ambient;
        float clientNear;

        public override double ExecuteOrder() => 0.3;

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity("EntityResoluteRift", typeof(EntityResoluteRift));
        }

        // ================================================================ server

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            storms = api.ModLoader.GetModSystem<ResoluteStormSystem>();
            api.Event.RegisterGameTickListener(OnServerTick, 500, 700);
            api.Event.OnEntityDespawn += (e, reason) => animals.Remove(e.EntityId);
        }

        ResoluteConfig Cfg => StandResoluteMod.Config;

        void OnServerTick(float dt)
        {
            var cfg = Cfg;
            var players = sapi.World.AllOnlinePlayers.OfType<IServerPlayer>()
                .Where(p => p.ConnectionState == EnumClientState.Playing && p.Entity != null).ToArray();
            if (players.Length == 0) return;

            // Every rift near any player
            var rifts = new HashSet<EntityResoluteRift>();
            foreach (var plr in players)
            {
                foreach (var e in sapi.World.GetEntitiesAround(plr.Entity.Pos.XYZ, 96, 64, e => e is EntityResoluteRift rr && rr.Alive && !rr.IsSanzu))
                    rifts.Add((EntityResoluteRift)e);
            }

            // Spawning during storms
            if (storms != null && storms.StormActive && cfg.ResoluteRiftsEnabled)
            {
                spawnAccum += dt;
                if (spawnAccum >= Math.Max(1f, cfg.SpawnIntervalSeconds))
                {
                    spawnAccum = 0;
                    foreach (var plr in players) TrySpawnFor(plr, rifts);
                }
            }

            beaconAccum += dt;
            if (beaconAccum >= 1.5f && sapi.ModLoader.IsModEnabled("stabilityspikes"))
            {
                beaconAccum = 0;
                foreach (var rift in rifts.ToArray())
                {
                    if (BeaconNear(rift, players)) { Close(rift); rifts.Remove(rift); }
                }
            }

            foreach (var plr in players) UpdatePlayer(plr, rifts, dt);
            foreach (var rift in rifts) AffectAnimals(rift);
            foreach (var plr in players) if (HandPresentFor(plr.Entity)) BurnDrifters(plr.Entity);
        }

        // ---------------------------------------------------------------- spawning

        void TrySpawnFor(IServerPlayer plr, HashSet<EntityResoluteRift> rifts)
        {
            var cfg = Cfg;
            var ppos = plr.Entity.Pos;
            int near = rifts.Count(r => r.Pos.DistanceTo(ppos.XYZ) < 96);
            if (near >= cfg.MaxResoluteRiftsPerPlayer) return;
            if (sapi.World.Rand.NextDouble() > cfg.ResoluteRiftSpawnChance) return;

            var rand = sapi.World.Rand;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                double dist = cfg.ResoluteRiftMinDistance + rand.NextDouble() * Math.Max(1, cfg.ResoluteRiftMaxDistance - cfg.ResoluteRiftMinDistance);
                double ang = rand.NextDouble() * GameMath.TWOPI;
                int x = (int)(ppos.X + Math.Cos(ang) * dist);
                int z = (int)(ppos.Z + Math.Sin(ang) * dist);
                var bpos = new BlockPos(x, 0, z, ppos.Dimension);
                if (sapi.World.BlockAccessor.GetChunkAtBlockPos(bpos) == null) continue;
                int surface = sapi.World.BlockAccessor.GetRainMapHeightAt(bpos);
                if (surface <= 0) continue;
                bpos.Y = surface;
                if (sapi.World.BlockAccessor.GetBlock(bpos, BlockLayersAccess.Fluid).IsLiquid()) continue;

                if (IsNaturalSiteBlocked(new BlockPos(x, surface + 1, z, ppos.Dimension))) continue;
                var rift = Spawn(new Vec3d(x + 0.5, surface + 1.0, z + 0.5), ppos.Dimension, storms.Data.StormId, 1f);
                if (rift != null) rifts.Add(rift);
                return;
            }
        }

        private bool IsNaturalSiteBlocked(BlockPos site)
        {
            if (inPlayerRegion == null)
            {
                var regions = sapi.ModLoader.GetModSystem("RustRemover.PlayerRegions");
                inPlayerRegion = regions?.GetType().GetMethod("BlocksNaturalRift", new[] { typeof(BlockPos) })
                    ?.CreateDelegate<System.Func<BlockPos, bool>>(regions) ?? (_ => false);
            }
            return inPlayerRegion(site);
        }

        public EntityResoluteRift Spawn(Vec3d pos, int dimension, int stormId, float size, bool sanzu = false)
        {
            var type = sapi.World.GetEntityType(sanzu ? SanzuCode : RiftCode);
            if (type == null) return null;
            var e = sapi.World.ClassRegistry.CreateEntity(type) as EntityResoluteRift;
            if (e == null) return null;
            e.Pos.SetPosWithDimension(new Vec3d(pos.X, pos.Y + dimension * BlockPos.DimensionBoundary, pos.Z));
            e.Pos.Yaw = (float)(sapi.World.Rand.NextDouble() * GameMath.TWOPI);
            e.WatchedAttributes.SetInt(ResoluteStormSystem.StormIdAttr, stormId);
            e.RiftSize = size;
            sapi.World.SpawnEntity(e);
            EntityResoluteRift.Burst(sapi.World, e.Pos.XYZ, sanzu);
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-active"), e.Pos.X, e.Pos.InternalY, e.Pos.Z, null, false, 48, 1f);
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/deepbell"), e.Pos.X, e.Pos.InternalY, e.Pos.Z, null, false, 48, 0.5f);
            return e;
        }

        public void Close(EntityResoluteRift rift)
        {
            if (rift == null || !rift.Alive) return;
            EntityResoluteRift.Burst(sapi.World, rift.Pos.XYZ, rift.IsSanzu);
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-breakdimension"), rift.Pos.X, rift.Pos.InternalY, rift.Pos.Z, null, false, 48, 1f);
            rift.Die(EnumDespawnReason.Expire);
        }

        /// <summary>Close every rift that belongs to a storm (called when the storm ends).</summary>
        public void CloseStormRifts()
        {
            foreach (var e in sapi.World.LoadedEntities.Values.ToArray())
            {
                if (e is EntityResoluteRift r && r.Alive && r.WatchedAttributes.GetInt(ResoluteStormSystem.StormIdAttr, 0) > 0) Close(r);
            }
        }

        // ---------------------------------------------------------------- unstable beacon

        static bool IsUnstableBeacon(CollectibleObject c) =>
            c?.Code != null && c.Code.Domain == "stabilityspikes" && c.Code.Path.StartsWith("unstablebeacon");

        bool BeaconNear(EntityResoluteRift rift, IServerPlayer[] players)
        {
            var cfg = Cfg;
            foreach (var plr in players)
            {
                var pe = plr.Entity;
                if (pe.Pos.Dimension != rift.Pos.Dimension || pe.Pos.DistanceTo(rift.Pos.XYZ) > cfg.UnstableBeaconHeldRange + 1.5) continue;
                if (IsUnstableBeacon(pe.RightHandItemSlot?.Itemstack?.Collectible) || IsUnstableBeacon(pe.LeftHandItemSlot?.Itemstack?.Collectible)) return true;
            }

            return HasPlacedUnstableBeacon(sapi.World.BlockAccessor, rift.Pos.AsBlockPos, cfg.UnstableBeaconRange);
        }

        internal static bool HasPlacedUnstableBeacon(IBlockAccessor blocks, BlockPos center, float radius)
        {
            if (radius <= 0 || !float.IsFinite(radius)) return false;
            int r = (int)Math.Ceiling(radius);
            var at = center.Copy();
            for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
            for (int z = -r; z <= r; z++)
            {
                if ((double)x * x + (double)y * y + (double)z * z > (double)radius * radius) continue;
                at.Set(center.X + x, center.Y + y, center.Z + z);
                if (blocks.IsValidPos(at) && IsUnstableBeacon(blocks.GetBlock(at))) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- players

        void UpdatePlayer(IServerPlayer plr, HashSet<EntityResoluteRift> rifts, float dt)
        {
            var cfg = Cfg;
            var pe = plr.Entity;
            float radius = Math.Max(2f, cfg.ResoluteRiftRadius);
            double best = double.MaxValue;
            foreach (var r in rifts)
            {
                if (r.Pos.Dimension != pe.Pos.Dimension) continue;
                best = Math.Min(best, r.Pos.DistanceTo(pe.Pos.XYZ));
            }

            bool inRange = best <= radius;
            float near = inRange ? 1f : best < radius * 2.5 ? (float)(1 - (best - radius) / (radius * 1.5)) : 0f;

            var wa = pe.WatchedAttributes;
            double stab = wa.GetDouble("temporalStability", 1);
            if (inRange && stab < 1)
            {
                stab = Math.Min(1, stab + cfg.StabilityGainPerSecond * dt);
                wa.SetDouble("temporalStability", stab);
            }

            float gold = wa.GetFloat(GoldenAttr, 0);
            float newGold = gold;
            if (inRange && stab >= 0.995) newGold += dt / Math.Max(1f, cfg.GoldenFillSeconds);
            else if (!inRange) newGold -= dt / Math.Max(1f, cfg.GoldenFadeSeconds);
            newGold = GameMath.Clamp(newGold, 0, 1);
            if (newGold != gold) wa.SetFloat(GoldenAttr, newGold);

            float oldNear = wa.GetFloat(NearAttr, 0);
            if (Math.Abs(oldNear - near) > 0.04f || (near == 0 && oldNear != 0)) wa.SetFloat(NearAttr, near);
        }

        // ---------------------------------------------------------------- giant hand

        /// <summary>The giant hand shows for a player whose stability gear is fully golden.</summary>
        public static bool HandPresentFor(Entity player) =>
            StandResoluteMod.Config.GiantHandEnabled && player != null && player.WatchedAttributes.GetFloat(GoldenAttr, 0) >= 0.999f;

        // While the hand looms, drifters near that player burst into flame.
        void BurnDrifters(EntityPlayer pe)
        {
            foreach (var e in sapi.World.GetEntitiesAround(pe.Pos.XYZ, 40, 24, e => e.Alive && e.Code?.Path?.StartsWith("drifter-") == true && e.Code.Domain == "game"))
            {
                if (!e.IsOnFire) e.Ignite();
            }
        }

        // ---------------------------------------------------------------- animals

        static bool IsAffectedAnimal(Entity e)
        {
            if (!(e is EntityAgent) || !e.Alive) return false;
            if (e is EntityPlayer || e is EntityValkoyev || e is EntityResoluteRift) return false;
            if (EntityValkoyev.IsTemporalFoe(e)) return false;
            return e.GetBehavior<EntityBehaviorTaskAI>() != null;
        }

        static bool IsFlee(IAiTask t) => t.GetType().Name.Contains("Flee");

        static Entity TargetOf(IAiTask t)
        {
            if (t is AiTaskBaseTargetable a) return a.TargetEntity;
            if (t is AiTaskBaseTargetableR b) return b.TargetEntity;
            return null;
        }

        static bool IsTargeting(IAiTask t) => (t is AiTaskBaseTargetable || t is AiTaskBaseTargetableR) && !IsFlee(t);

        void AffectAnimals(EntityResoluteRift rift)
        {
            var cfg = Cfg;
            float radius = Math.Max(2f, cfg.ResoluteRiftRadius);
            long now = sapi.World.ElapsedMilliseconds;
            var center = rift.Pos.XYZ.Add(0, 1.6, 0);

            foreach (var e in sapi.World.GetEntitiesAround(rift.Pos.XYZ, radius, radius, IsAffectedAnimal))
            {
                var agent = (EntityAgent)e;
                var tai = e.GetBehavior<EntityBehaviorTaskAI>();
                var tm = tai.TaskManager;
                if (!animals.TryGetValue(e.EntityId, out var st))
                {
                    st = new AnimalState();
                    animals[e.EntityId] = st;
                }
                if (!st.Hooked)
                {
                    st.Hooked = true;
                    long id = e.EntityId;
                    tm.OnShouldExecuteTask += task => AllowTask(id, task);
                }

                // Hostile toward a player? Forget them and wander off.
                bool chasing = tm.ActiveTasksBySlot.Any(t => t != null && IsTargeting(t) && TargetOf(t) is EntityPlayer);
                st.CalmUntil = now + (long)(cfg.HostileCalmSeconds * 1000);
                if (chasing)
                {
                    st.StareUntil = 0;
                    st.StareCooldownUntil = now + 20000;
                    tm.StopTasks();
                    tai.PathTraverser?.Stop();
                    var wander = tm.AllTasks.FirstOrDefault(t => t is AiTaskWander || t is AiTaskWanderR);
                    if (wander != null) tm.ExecuteTask(wander, wander.Slot);
                    continue;
                }

                // Stop and stare in awe.
                if (st.StareUntil <= now && st.StareCooldownUntil <= now)
                {
                    st.StareUntil = now + (long)(cfg.AnimalStareSeconds * 1000);
                    st.StareCooldownUntil = st.StareUntil + (long)(cfg.AnimalStareCooldownSeconds * 1000);
                    st.StareAt = center;
                    tm.StopTasks();
                }
                if (st.StareUntil > now)
                {
                    tai.PathTraverser?.Stop();
                    agent.Controls.WalkVector.Set(0, 0, 0);
                    agent.Controls.StopAllMovement();
                    agent.Pos.Motion.X = 0; agent.Pos.Motion.Z = 0;
                    var at = st.StareAt ?? center;
                    float yaw = (float)Math.Atan2(at.X - e.Pos.X, at.Z - e.Pos.Z);
                    agent.Pos.Yaw = yaw;
                    agent.BodyYaw = yaw;
                }

                // Ready to breed (respects the animal's own cooldown and pregnancy).
                if (cfg.RiftsEncourageBreeding && sapi.World.Calendar.TotalDays >= st.NextBreedCheck)
                {
                    st.NextBreedCheck = sapi.World.Calendar.TotalDays + 0.02;
                    EncourageBreeding(e);
                }
            }
        }

        bool AllowTask(long entityId, IAiTask task)
        {
            if (!animals.TryGetValue(entityId, out var st)) return true;
            long now = sapi.World.ElapsedMilliseconds;
            if (st.StareUntil > now) return false;
            if (st.CalmUntil > now && IsTargeting(task)) return false;
            return true;
        }

        void EncourageBreeding(Entity e)
        {
            var mb = e.GetBehavior<EntityBehaviorMultiplyBase>();
            if (mb == null) return;
            if (mb is EntityBehaviorMultiply m && m.IsPregnant) return;
            if (mb.TotalDaysCooldownUntil > sapi.World.Calendar.TotalDays) return;
            var hunger = e.WatchedAttributes.GetTreeAttribute("hunger");
            if (hunger == null)
            {
                hunger = new TreeAttribute();
                e.WatchedAttributes["hunger"] = hunger;
            }
            float sat = hunger.GetFloat("saturation", 0);
            if (sat >= mb.PortionsEatenForMultiply) return;
            hunger.SetFloat("saturation", mb.PortionsEatenForMultiply);
            e.WatchedAttributes.MarkPathDirty("hunger");
        }

        // ================================================================ client

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterGameTickListener(OnClientTick, 50);
        }

        void OnClientTick(float dt)
        {
            var pe = capi.World.Player?.Entity;
            if (pe == null) return;
            float target = pe.WatchedAttributes.GetFloat(NearAttr, 0);
            clientNear += GameMath.Clamp(target - clientNear, -dt * 0.4f, dt * 0.4f);

            if (ambient == null)
            {
                ambient = new AmbientModifier
                {
                    AmbientColor = new WeightedFloatArray(new float[] { 1.45f, 1.2f, 0.55f, 1f }, 0),
                    FogColor = new WeightedFloatArray(new float[] { 1f, 0.82f, 0.35f, 1f }, 0),
                    FogDensity = new WeightedFloat(0.006f, 0),
                    FogBrightness = new WeightedFloat(1.4f, 0),
                    SceneBrightness = new WeightedFloat(1.3f, 0),
                    CloudBrightness = new WeightedFloat(1.4f, 0),
                }.EnsurePopulated();
                capi.Ambient.CurrentModifiers["standresolute-rift"] = ambient;
            }
            float w = clientNear * 0.85f;
            ambient.AmbientColor.Weight = w;
            ambient.FogColor.Weight = w;
            ambient.FogDensity.Weight = w * 0.5f;
            ambient.FogBrightness.Weight = w * 0.7f;
            ambient.SceneBrightness.Weight = w * 0.6f;
            ambient.CloudBrightness.Weight = w * 0.6f;
        }
    }
}
