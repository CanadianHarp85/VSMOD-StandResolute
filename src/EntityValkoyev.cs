using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace StandResolute
{
    public enum EnumValkFlight { Walk = 0, Hover = 1, Landing = 2, Ascend = 3 }

    /// <summary>
    /// A winged, armoured guardian. Peaceful toward players unless attacked, hunts drifters,
    /// and switches between walking and hovering.
    /// </summary>
    public class EntityValkoyev : EntityPlayerBot
    {
        public const string FlightModeAttr = "standresolute-flight";
        const string EquippedAttr = "standresolute-equipped";

        float modeTimer;
        float ascendTimer;
        float wobble;
        Vec3d home;
        Vec3d wanderTarget;
        float wanderTimer;
        long lastAttackerId;
        long lastAttackedMs = -999999;

        static readonly byte[] glow = new byte[] { 9, 3, 6 };

        /// <summary>Drifters, bowtorns and shivers.</summary>
        public static bool IsTemporalFoe(Entity e)
        {
            string p = e?.Code?.Path;
            if (p == null || e.Code.Domain != "game") return false;
            return p.StartsWith("drifter-") || p.StartsWith("bowtorn-") || p.StartsWith("shiver-");
        }

        public EnumValkFlight FlightMode
        {
            get => (EnumValkFlight)WatchedAttributes.GetInt(FlightModeAttr, 0);
            set => WatchedAttributes.SetInt(FlightModeAttr, (int)value);
        }

        public override bool ApplyGravity => !Alive || FlightMode == EnumValkFlight.Walk;

        public override byte[] LightHsv { get => Alive ? glow : null; set { } }

        public override void Initialize(EntityProperties properties, ICoreAPI api, long chunkindex3d)
        {
            base.Initialize(properties, api, chunkindex3d);
            wobble = (float)api.World.Rand.NextDouble() * 10f;
            if (api.Side == EnumAppSide.Server)
            {
                var cfg = StandResoluteMod.Config;
                modeTimer = FlightMode == EnumValkFlight.Walk
                    ? RandRange(cfg.WalkSecondsMin, cfg.WalkSecondsMax)
                    : RandRange(cfg.HoverSecondsMin, cfg.HoverSecondsMax);
            }
        }

        float RandRange(float min, float max) => min + (float)World.Rand.NextDouble() * Math.Max(0, max - min);

        public override void OnEntitySpawn()
        {
            base.OnEntitySpawn();
            if (World.Side == EnumAppSide.Server) EnsureEquipped();
        }

        public override void OnEntityLoaded()
        {
            base.OnEntityLoaded();
            if (World.Side == EnumAppSide.Client && Properties.Client.Renderer is EntityShapeRenderer esr) esr.DoRenderHeldItem = true;
            if (World.Side == EnumAppSide.Server) EnsureEquipped();
        }

        // ------------------------------------------------------------ gear

        static ItemStack FirstStack(IWorldAccessor world, params string[] codes)
        {
            foreach (var code in codes)
            {
                var item = world.GetItem(new AssetLocation(code));
                if (item != null) return new ItemStack(item);
            }
            return null;
        }

        public static ItemStack ArmorStack(IWorldAccessor world, string part)
        {
            return FirstStack(world,
                $"game:armor-{part}-plate-meteoricsteel",
                $"meteoricsteel:armor-{part}-plate-meteoricsteel",
                $"meteoricsteel:armor-{part}-plate",
                $"game:armor-{part}-plate-meteoriciron");
        }

        public static ItemStack SpearStack(IWorldAccessor world)
        {
            return FirstStack(world,
                "game:spear-generic-meteoricsteel",
                "meteoricsteel:spear-generic-meteoricsteel",
                "meteoricsteel:spear-meteoricsteel",
                "game:spear-generic-meteoriciron");
        }

        public static ItemStack AmuletStack(IWorldAccessor world) => FirstStack(world, "game:clothes-neck-gear-amulet-temporal");

        void EnsureEquipped()
        {
            if (WatchedAttributes.GetBool(EquippedAttr)) return;
            var bh = GetBehavior<EntityBehaviorSeraphInventory>();
            if (bh?.Inventory == null) return;
            var inv = bh.Inventory;

            void Put(EnumCharacterDressType slot, ItemStack stack)
            {
                if (stack == null) return;
                inv[(int)slot].Itemstack = stack;
                inv[(int)slot].MarkDirty();
            }
            Put(EnumCharacterDressType.ArmorHead, ArmorStack(World, "head"));
            Put(EnumCharacterDressType.ArmorBody, ArmorStack(World, "body"));
            Put(EnumCharacterDressType.ArmorLegs, ArmorStack(World, "legs"));
            Put(EnumCharacterDressType.Neck, AmuletStack(World));
            var spear = SpearStack(World);
            if (spear != null) { inv[15].Itemstack = spear; inv[15].MarkDirty(); }

            bh.storeInv();
            WatchedAttributes.SetBool(EquippedAttr, true);
            WatchedAttributes.MarkAllDirty();
        }

        // ------------------------------------------------------------ damage

        public override bool ShouldReceiveDamage(DamageSource damageSource, float damage)
        {
            if (damageSource.Source == EnumDamageSource.Fall) return false;
            return base.ShouldReceiveDamage(damageSource, damage);
        }

        public override bool ReceiveDamage(DamageSource damageSource, float damage)
        {
            if (damageSource.Type != EnumDamageType.Heal)
            {
                // Full plate: shrug off part of every blow.
                damage *= 0.6f;
                var cause = damageSource.GetCauseEntity();
                if (cause != null && cause != this)
                {
                    lastAttackerId = cause.EntityId;
                    lastAttackedMs = World.ElapsedMilliseconds;
                }
            }
            return base.ReceiveDamage(damageSource, damage);
        }

        public Entity RecentAttacker()
        {
            if (World.ElapsedMilliseconds - lastAttackedMs > 30000) return null;
            var e = World.GetEntityById(lastAttackerId);
            return e != null && e.Alive ? e : null;
        }

        public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource damageSourceForDeath = null)
        {
            bool wasAlive = Alive;
            base.Die(reason, damageSourceForDeath);
            if (World.Side == EnumAppSide.Server && wasAlive && reason == EnumDespawnReason.Death) DropLoot();
            if (World.Side == EnumAppSide.Server && reason == EnumDespawnReason.Expire) SpawnArrivalParticles(World, Pos.XYZ);
        }

        void DropLoot()
        {
            var cfg = StandResoluteMod.Config;
            var rand = World.Rand;
            var drops = new List<ItemStack>();

            var gear = World.GetItem(new AssetLocation("game:gear-temporal"));
            if (gear != null && cfg.TemporalGearsDropped > 0) drops.Add(new ItemStack(gear, cfg.TemporalGearsDropped));

            if (World.Api.ModLoader.IsModEnabled("stabilityspikes") && rand.NextDouble() < cfg.GlowingBrickChance)
            {
                var brick = World.GetItem(new AssetLocation("stabilityspikes:glowingbrick"));
                if (brick != null) drops.Add(new ItemStack(brick, 1));
            }

            if (rand.NextDouble() < cfg.EnlightenedGlassChance)
            {
                var glass = World.GetBlock(new AssetLocation("standresolute:enlightenedglass"));
                if (glass != null) drops.Add(new ItemStack(glass, 1 + rand.Next(2)));
            }

            if (rand.NextDouble() < cfg.WhiteClothChance)
            {
                var cloth = World.GetItem(new AssetLocation("game:cloth-white"));
                if (cloth != null) drops.Add(new ItemStack(cloth, 1 + rand.Next(3)));
            }

            var bh = GetBehavior<EntityBehaviorSeraphInventory>();
            if (bh?.Inventory != null)
            {
                int[] gearSlots = { (int)EnumCharacterDressType.ArmorHead, (int)EnumCharacterDressType.ArmorBody, (int)EnumCharacterDressType.ArmorLegs, (int)EnumCharacterDressType.Neck, 15 };
                foreach (int s in gearSlots)
                {
                    var st = bh.Inventory[s].Itemstack;
                    if (st != null && rand.NextDouble() < cfg.GearPieceDropChance) drops.Add(st.Clone());
                }
            }

            var at = Pos.XYZ.Add(0, 0.5, 0);
            foreach (var st in drops)
            {
                World.SpawnItemEntity(st, at, new Vec3d(rand.NextDouble() * 0.2 - 0.1, 0.15, rand.NextDouble() * 0.2 - 0.1));
            }
        }

        // ------------------------------------------------------------ flight

        /// <summary>Leave the world upward (used when a Resolute Storm ends).</summary>
        public void Ascend()
        {
            FlightMode = EnumValkFlight.Ascend;
            ascendTimer = 5f;
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side != EnumAppSide.Server || !Alive) return;

            var cfg = StandResoluteMod.Config;
            if (home == null) home = Pos.XYZ;
            wobble += dt;

            var mode = FlightMode;
            modeTimer -= dt;

            switch (mode)
            {
                case EnumValkFlight.Walk:
                    if (modeTimer <= 0 && OnGround)
                    {
                        FlightMode = EnumValkFlight.Hover;
                        modeTimer = RandRange(cfg.HoverSecondsMin, cfg.HoverSecondsMax);
                        home = Pos.XYZ;
                    }
                    break;
                case EnumValkFlight.Hover:
                    if (modeTimer <= 0) FlightMode = EnumValkFlight.Landing;
                    break;
                case EnumValkFlight.Landing:
                    if (OnGround || HeightAboveGround() < 0.15)
                    {
                        FlightMode = EnumValkFlight.Walk;
                        modeTimer = RandRange(cfg.WalkSecondsMin, cfg.WalkSecondsMax);
                        Pos.Motion.Y = 0;
                    }
                    break;
                case EnumValkFlight.Ascend:
                    ascendTimer -= dt;
                    if (ascendTimer <= 0) { Die(EnumDespawnReason.Expire); return; }
                    break;
            }

            mode = FlightMode;
            bool airborne = mode != EnumValkFlight.Walk;
            if (airborne)
            {
                if (!AnimManager.IsAnimationActive("hover")) AnimManager.StartAnimation("hover");
                Fly(dt, mode, cfg);
            }
            else if (AnimManager.IsAnimationActive("hover"))
            {
                AnimManager.StopAnimation("hover");
            }
        }

        double GroundY()
        {
            var ba = World.BlockAccessor;
            var bp = new BlockPos((int)Math.Floor(Pos.X), (int)Math.Floor(Pos.Y), (int)Math.Floor(Pos.Z), Pos.Dimension);
            int startY = bp.Y;
            for (int i = 0; i < 48; i++)
            {
                bp.Y = startY - i;
                if (bp.Y < 0) break;
                Block b = ba.GetBlock(bp);
                var boxes = b.GetCollisionBoxes(ba, bp);
                if (boxes != null && boxes.Length > 0)
                {
                    float top = 0;
                    foreach (var box in boxes) top = Math.Max(top, box.Y2);
                    return bp.Y + top;
                }
            }
            return Pos.Y - 48;
        }

        double HeightAboveGround() => Pos.Y % BlockPos.DimensionBoundary - (GroundY() % BlockPos.DimensionBoundary);

        Entity FlightTarget()
        {
            var attacker = RecentAttacker();
            if (attacker != null && attacker.Pos.DistanceTo(Pos) < 40) return attacker;
            return World.GetNearestEntity(Pos.XYZ, 32, 16, e => e.Alive && IsTemporalFoe(e));
        }

        void Fly(float dt, EnumValkFlight mode, ResoluteConfig cfg)
        {
            // We steer ourselves while airborne; ground pathing would fight us.
            Controls.WalkVector.Set(0, 0, 0);
            var tai = GetBehavior<EntityBehaviorTaskAI>();
            if (tai?.PathTraverser != null && tai.PathTraverser.Active) tai.PathTraverser.Stop();

            double groundY = GroundY();
            double targetY;
            double hx = 0, hz = 0;
            double speed = 0.045;

            if (mode == EnumValkFlight.Ascend)
            {
                Pos.Motion.Set(Pos.Motion.X * 0.9, 0.12, Pos.Motion.Z * 0.9);
                return;
            }

            Entity target = mode == EnumValkFlight.Hover ? FlightTarget() : null;
            if (target != null)
            {
                // Hold a spot just above and beside the target.
                double dx = Pos.X - target.Pos.X, dz = Pos.Z - target.Pos.Z;
                double d = Math.Sqrt(dx * dx + dz * dz);
                if (d < 0.01) { dx = 1; d = 1; }
                double gx = target.Pos.X + dx / d * 2.5, gz = target.Pos.Z + dz / d * 2.5;
                hx = gx - Pos.X; hz = gz - Pos.Z;
                targetY = Math.Max(groundY + 1.2, target.Pos.Y + 2.4);
                speed = 0.07;
                FaceTowards(target.Pos.X - Pos.X, target.Pos.Z - Pos.Z, dt);
            }
            else
            {
                wanderTimer -= dt;
                if (wanderTarget == null || wanderTimer <= 0 || wanderTarget.HorizontalSquareDistanceTo(Pos.X, Pos.Z) < 1)
                {
                    double a = World.Rand.NextDouble() * GameMath.TWOPI, r = 3 + World.Rand.NextDouble() * 9;
                    wanderTarget = new Vec3d(home.X + Math.Cos(a) * r, 0, home.Z + Math.Sin(a) * r);
                    wanderTimer = 6 + (float)World.Rand.NextDouble() * 6;
                }
                hx = wanderTarget.X - Pos.X; hz = wanderTarget.Z - Pos.Z;
                targetY = mode == EnumValkFlight.Landing ? groundY : groundY + cfg.HoverHeight + Math.Sin(wobble * 1.3) * 0.35;
                if (mode == EnumValkFlight.Landing) { hx *= 0.2; hz *= 0.2; }
                if (hx * hx + hz * hz > 0.04) FaceTowards(hx, hz, dt);
            }

            double hd = Math.Sqrt(hx * hx + hz * hz);
            double vx = 0, vz = 0;
            if (hd > 0.3)
            {
                double s = Math.Min(speed, hd * 0.05);
                vx = hx / hd * s; vz = hz / hd * s;
            }
            double vy = GameMath.Clamp((targetY - Pos.Y) * 0.08, mode == EnumValkFlight.Landing ? -0.06 : -0.09, 0.08);

            Pos.Motion.X += (vx - Pos.Motion.X) * 0.25;
            Pos.Motion.Z += (vz - Pos.Motion.Z) * 0.25;
            Pos.Motion.Y = vy;
        }

        void FaceTowards(double dx, double dz, float dt)
        {
            float yaw = (float)Math.Atan2(dx, dz);
            float diff = GameMath.AngleRadDistance(Pos.Yaw, yaw);
            Pos.Yaw += GameMath.Clamp(diff, -4 * dt, 4 * dt);
            Pos.Yaw %= GameMath.TWOPI;
            BodyYaw = Pos.Yaw;
        }

        // ------------------------------------------------------------ fx

        public static void SpawnArrivalParticles(IWorldAccessor world, Vec3d pos)
        {
            var props = new SimpleParticleProperties(
                40, 60, ColorUtil.ToRgba(230, 255, 230, 140),
                pos.AddCopy(-0.6, 0, -0.6), pos.AddCopy(0.6, 2.4, 0.6),
                new Vec3f(-0.6f, -0.2f, -0.6f), new Vec3f(0.6f, 0.8f, 0.6f),
                1.4f, -0.05f, 0.25f, 0.6f, EnumParticleModel.Quad);
            props.VertexFlags = 255 & VertexFlags.GlowLevelBitMask;
            props.SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -0.3f);
            world.SpawnParticles(props);
        }
    }
}
