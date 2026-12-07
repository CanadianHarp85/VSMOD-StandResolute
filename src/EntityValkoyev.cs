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
        /// <summary>Set by the server while this Valkoyev should stand and stare at the Thunderlord.</summary>
        public const string DaveStareAttr = "standresolute-davestare";

        /// <summary>Client only: seconds until the next sonic blast fired at the Thunderlord.</summary>
        public float ClientBlastTimer = 5f;
        /// <summary>Set by the server while the giant golden hand looms over a nearby player.</summary>
        public const string KneelAttr = "standresolute-kneel";
        float daveCheckAccum;
        bool taskHooked;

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

        public const string ForceTargetAttr = "standresolute-forcetarget", ForceUntilAttr = "standresolute-forceuntil";

        /// <summary>A target set by another mod (e.g. Lost Relics' Thunderlord Echo): attack it above all else.</summary>
        public Entity ForcedTarget()
        {
            if (Attributes.GetLong(ForceUntilAttr) <= World.ElapsedMilliseconds) return null;
            var e = World.GetEntityById(Attributes.GetLong(ForceTargetAttr));
            return e != null && e.Alive && e.Pos.Dimension == Pos.Dimension ? e : null;
        }

        static readonly System.Reflection.FieldInfo AttackedByField = typeof(AiTaskBaseTargetable).GetField("attackedByEntity",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        static readonly System.Reflection.FieldInfo AttackedByMsField = typeof(AiTaskBaseTargetable).GetField("attackedByEntityMs",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        /// <summary>Make the melee/ranged tasks treat the forced target like someone who attacked us.</summary>
        void PushForcedTarget(Entity target)
        {
            var tm = GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            if (tm?.AllTasks == null || AttackedByField == null) return;
            foreach (var t in tm.AllTasks)
            {
                if (t is not AiTaskBaseTargetable bt) continue;
                AttackedByField.SetValue(bt, target);
                AttackedByMsField?.SetValue(bt, World.ElapsedMilliseconds);
            }
        }

        public Entity RecentAttacker()
        {
            var forced = ForcedTarget();
            if (forced != null) return forced;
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
        bool PlayerNearby(float range)
        {
            foreach (var p in World.AllOnlinePlayers)
            {
                var e = p.Entity;
                if (e != null && e.Alive && e.Pos.Dimension == Pos.Dimension && e.Pos.SquareDistanceTo(Pos.XYZ) <= range * range) return true;
            }
            return false;
        }

        public void Ascend()
        {
            FlightMode = EnumValkFlight.Ascend;
            ascendTimer = 5f;
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side == EnumAppSide.Client && Alive) ClientKneelTick();
            if (World.Side != EnumAppSide.Server || !Alive) return;

            var cfg = StandResoluteMod.Config;
            if (home == null) home = Pos.XYZ;
            wobble += dt;

            daveCheckAccum += dt;
            if (daveCheckAccum >= 1f)
            {
                daveCheckAccum = 0;
                var forcedTarget = ForcedTarget();
                if (forcedTarget != null)
                {
                    PushForcedTarget(forcedTarget);
                    if (FlightMode == EnumValkFlight.Walk) { FlightMode = EnumValkFlight.Hover; modeTimer = 30f; home = Pos.XYZ; }
                }
                // Lifetime: after ~8 minutes, fly away unless a player is close by.
                double age = Attributes.GetDouble("standresolute-age") + 1;
                Attributes.SetDouble("standresolute-age", age);
                if (FlightMode != EnumValkFlight.Ascend && cfg.ValkoyevLifetimeMinutes > 0
                    && age >= cfg.ValkoyevLifetimeMinutes * 60 && !PlayerNearby(cfg.ValkoyevDespawnPlayerRange))
                {
                    Ascend();
                }
                bool kneel = ShouldKneel();
                if (kneel != WatchedAttributes.GetBool(KneelAttr))
                {
                    WatchedAttributes.SetBool(KneelAttr, kneel);
                    if (kneel)
                    {
                        GetBehavior<EntityBehaviorTaskAI>()?.TaskManager.StopTasks();
                        if (FlightMode == EnumValkFlight.Hover) FlightMode = EnumValkFlight.Landing;
                    }
                }
                bool stare = !kneel && ShouldStareAtThunderlord();
                if (stare != WatchedAttributes.GetBool(DaveStareAttr))
                {
                    WatchedAttributes.SetBool(DaveStareAttr, stare);
                    if (stare) GetBehavior<EntityBehaviorTaskAI>()?.TaskManager.StopTasks();
                }
                HookTasks();
            }
            if (WatchedAttributes.GetBool(KneelAttr) && FlightMode == EnumValkFlight.Landing)
            {
                // come down first, then kneel
                if (OnGround || HeightAboveGround() < 0.15) { FlightMode = EnumValkFlight.Walk; Pos.Motion.Y = 0; }
                else { Fly(dt, EnumValkFlight.Landing, cfg); return; }
            }
            if ((WatchedAttributes.GetBool(DaveStareAttr) || WatchedAttributes.GetBool(KneelAttr)) && FlightMode != EnumValkFlight.Ascend)
            {
                // Stand (or hang in the air) perfectly still. Clients turn us toward the giant.
                Controls.WalkVector.Set(0, 0, 0);
                var tai = GetBehavior<EntityBehaviorTaskAI>();
                if (tai?.PathTraverser != null && tai.PathTraverser.Active) tai.PathTraverser.Stop();
                Pos.Motion.X = 0; Pos.Motion.Z = 0;
                if (FlightMode != EnumValkFlight.Walk) Pos.Motion.Y = 0;
                return;
            }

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

        void HookTasks()
        {
            if (taskHooked) return;
            var tm = GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            if (tm == null) return;
            taskHooked = true;
            tm.OnShouldExecuteTask += task => !WatchedAttributes.GetBool(DaveStareAttr) && !WatchedAttributes.GetBool(KneelAttr);
        }

        /// <summary>
        /// True when a player nearby can see the Thunderlord (their stability is very low or a strong
        /// temporal storm rages) and nothing is fighting us.
        /// </summary>
        bool ShouldKneel()
        {
            if (!StandResoluteMod.Config.GiantHandEnabled) return false;
            if (RecentAttacker() != null) return false;
            foreach (var plr in World.AllOnlinePlayers)
            {
                var pe = plr.Entity;
                if (pe == null || pe.Pos.Dimension != Pos.Dimension || pe.Pos.DistanceTo(Pos.XYZ) > 64) continue;
                if (ResoluteRiftSystem.HandPresentFor(pe)) return true;
            }
            return false;
        }

        static readonly AnimationMetaData KneelAnim = new AnimationMetaData { Code = "standresolute-kneel", Animation = "kneel", AnimationSpeed = 1f, Weight = 10f, SupressDefaultAnimation = true, BlendMode = EnumAnimationBlendMode.Average }.Init();

        void ClientKneelTick()
        {
            bool kneel = WatchedAttributes.GetBool(KneelAttr) && FlightMode == EnumValkFlight.Walk;
            bool active = AnimManager?.IsAnimationActive("standresolute-kneel") == true;
            if (kneel && !active) AnimManager?.StartAnimation(KneelAnim.Clone());
            else if (!kneel && active) AnimManager?.StopAnimation("standresolute-kneel");
        }

        bool ShouldStareAtThunderlord()
        {
            if (!StandResoluteMod.Config.ValkoyevStareAtThunderlord) return false;
            if (RecentAttacker() != null) return false;
            if (World.GetNearestEntity(Pos.XYZ, 16, 8, e => e.Alive && IsTemporalFoe(e)) != null) return false;
            foreach (var plr in World.AllOnlinePlayers)
            {
                var pe = plr.Entity;
                if (pe == null || pe.Pos.Dimension != Pos.Dimension || pe.Pos.DistanceTo(Pos.XYZ) > 48) continue;
                var bh = pe.GetBehavior<EntityBehaviorTemporalStabilityAffected>();
                if (bh != null && bh.GlichEffectStrength * 5 - 1.75 > 0.15) return true;
            }
            return false;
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
            if (attacker != null && (attacker.Pos.DistanceTo(Pos) < 40 || ForcedTarget() == attacker)) return attacker;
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
