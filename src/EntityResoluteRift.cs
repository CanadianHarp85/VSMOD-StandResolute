using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace StandResolute
{
    /// <summary>
    /// A blue Resolute or gold-and-silver Sanzu portal that opens during Resolute Storms. It does nothing by itself: the
    /// ResoluteRiftSystem applies its effects. It cannot be hurt or pushed, and it keeps
    /// spinning slowly. Storm rifts carry the storm id and close when the storm ends;
    /// rifts released from a bottle have id 0 and stay.
    /// </summary>
    public class EntityResoluteRift : Entity
    {
        public const string SizeAttr = "standresolute-riftsize";
        static readonly byte[] blueLight = new byte[] { 20, 5, 16 };
        static readonly byte[] sanzuLight = new byte[] { 9, 2, 16 };
        public bool IsSanzu => Code?.Path == "sanzurift";

        float particleAccum;
        float spin;

        public float RiftSize
        {
            get => WatchedAttributes.GetFloat(SizeAttr, 1f);
            set => WatchedAttributes.SetFloat(SizeAttr, value);
        }

        public override byte[] LightHsv { get => Alive ? (IsSanzu ? sanzuLight : blueLight) : null; set { } }
        public override bool IsInteractable => false;
        public override bool ApplyGravity => false;
        public override bool CanCollect(Entity byEntity) => false;

        public override bool ShouldReceiveDamage(DamageSource damageSource, float damage) => false;
        public override bool ReceiveDamage(DamageSource damageSource, float damage) => false;

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side != EnumAppSide.Client || !Alive) return;

            // Slow turn around the vertical axis.
            spin = (spin + dt * 0.6f) % GameMath.TWOPI;
            Pos.Yaw = spin;

            particleAccum += dt;
            if (particleAccum < 0.1f) return;
            particleAccum = 0;
            SpawnSwirl(dt);
        }

        // Motes that spiral in toward the middle of the ring.
        void SpawnSwirl(float dt)
        {
            var rand = World.Rand;
            var c = Pos.XYZ.Add(0, 1.6, 0);
            float r = 1.3f * RiftSize;
            for (int i = 0; i < 3; i++)
            {
                double a = rand.NextDouble() * GameMath.TWOPI;
                // the ring stands in the plane facing along the yaw
                double side = Math.Cos(a) * r, up = Math.Sin(a) * r;
                double sx = Math.Cos(Pos.Yaw) * side, sz = -Math.Sin(Pos.Yaw) * side;
                var p = new Vec3d(c.X + sx, c.Y + up, c.Z + sz);
                var v = new Vec3f((float)(-sx * 0.9), (float)(-up * 0.9), (float)(-sz * 0.9));
                var props = new SimpleParticleProperties(1, 1, IsSanzu ? (i % 2 == 0 ? ColorUtil.ToRgba(230, 255, 214, 90) : ColorUtil.ToRgba(230, 220, 235, 255)) : ColorUtil.ToRgba(230, 85, 182, 255), p, p, v, v, 1.1f, 0f, 0.25f, 0.5f, EnumParticleModel.Quad);
                props.VertexFlags = 255 & VertexFlags.GlowLevelBitMask;
                props.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120);
                World.SpawnParticles(props);
            }

            // A few sparks drifting up and away
            var up2 = new SimpleParticleProperties(0, 2, IsSanzu ? ColorUtil.ToRgba(200, 238, 238, 230) : ColorUtil.ToRgba(200, 145, 218, 255),
                c.AddCopy(-r, -r, -r), c.AddCopy(r, r, r),
                new Vec3f(-0.15f, 0.2f, -0.15f), new Vec3f(0.15f, 0.6f, 0.15f), 2.5f, -0.02f, 0.12f, 0.3f, EnumParticleModel.Quad);
            up2.VertexFlags = 255 & VertexFlags.GlowLevelBitMask;
            up2.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -80);
            World.SpawnParticles(up2);
        }

        /// <summary>Colored burst, used when a rift opens or closes.</summary>
        public static void Burst(IWorldAccessor world, Vec3d at, bool sanzu = false)
        {
            var c = at.AddCopy(0, 1.6, 0);
            var props = new SimpleParticleProperties(60, 80, sanzu ? ColorUtil.ToRgba(240, 255, 220, 100) : ColorUtil.ToRgba(240, 90, 185, 255),
                c.AddCopy(-0.4, -0.4, -0.4), c.AddCopy(0.4, 0.4, 0.4),
                new Vec3f(-3f, -2f, -3f), new Vec3f(3f, 3f, 3f), 1.2f, 0f, 0.3f, 0.7f, EnumParticleModel.Quad);
            props.VertexFlags = 255 & VertexFlags.GlowLevelBitMask;
            props.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150);
            world.SpawnParticles(props);
        }
    }
}
