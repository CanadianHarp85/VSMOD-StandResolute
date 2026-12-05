using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// Ranged attack: a ringing golden shockwave that strikes the target directly (no projectile).
    /// Only targets entityCodes, or whoever attacked us (retaliation).
    /// </summary>
    public class AiTaskSonicBlast : AiTaskBaseTargetable
    {
        float damage, minRange, maxRange, knockback;
        int damageTier, durationMs, releaseAtMs;
        long startMs;
        bool released;
        float turnSpeed = 6f;

        public AiTaskSonicBlast(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig) : base(entity, taskConfig, aiConfig)
        {
            damage = taskConfig["damage"].AsFloat(6f);
            damageTier = taskConfig["damageTier"].AsInt(3);
            minRange = taskConfig["minRange"].AsFloat(3.5f);
            maxRange = taskConfig["maxRange"].AsFloat(18f);
            knockback = taskConfig["knockbackStrength"].AsFloat(1.2f);
            durationMs = taskConfig["durationMs"].AsInt(1100);
            releaseAtMs = taskConfig["releaseAtMs"].AsInt(550);
        }

        public override bool ShouldExecute()
        {
            if (cooldownUntilMs > entity.World.ElapsedMilliseconds) return false;
            if (!PreconditionsSatisfied()) return false;

            targetEntity = null;
            if (ShouldRetaliateForRange(maxRange)) targetEntity = attackedByEntity;
            else if (entity is EntityValkoyev v && v.RecentAttacker() is Entity att && att.Pos.DistanceTo(entity.Pos) <= maxRange) targetEntity = att;
            else
            {
                targetEntity = entity.World.GetNearestEntity(entity.Pos.XYZ, maxRange, maxRange, e =>
                    IsTargetableEntity(e, maxRange) && !(e is EntityPlayer));
            }
            if (targetEntity == null) return false;
            double dist = targetEntity.Pos.DistanceTo(entity.Pos);
            if (dist < minRange || dist > maxRange) { targetEntity = null; return false; }
            if (!HasClearShot(targetEntity)) { targetEntity = null; return false; }
            return true;
        }

        bool HasClearShot(Entity t)
        {
            var from = entity.Pos.XYZ.Add(0, entity.LocalEyePos.Y, 0);
            var to = t.Pos.XYZ.Add(0, t.SelectionBox.Y2 / 2, 0);
            var sel = entity.World.InteresectionTester.GetSelectedBlock(from, to, (pos, block) =>
                block.CollisionBoxes != null && block.CollisionBoxes.Length > 0 && block.BlockMaterial != EnumBlockMaterial.Leaves);
            return sel == null;
        }

        public override void StartExecute()
        {
            base.StartExecute();
            startMs = entity.World.ElapsedMilliseconds;
            released = false;
            entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/deepbell"), entity.Pos.X, entity.Pos.Y, entity.Pos.Z, null, false, 32, 0.5f);
        }

        public override bool ContinueExecute(float dt)
        {
            if (targetEntity == null || !targetEntity.Alive) return false;
            float yaw = (float)Math.Atan2(targetEntity.Pos.X - entity.Pos.X, targetEntity.Pos.Z - entity.Pos.Z);
            float diff = GameMath.AngleRadDistance(entity.Pos.Yaw, yaw);
            entity.Pos.Yaw += GameMath.Clamp(diff, -turnSpeed * dt, turnSpeed * dt);
            entity.Pos.Yaw %= GameMath.TWOPI;
            entity.BodyYaw = entity.Pos.Yaw;

            long elapsed = entity.World.ElapsedMilliseconds - startMs;
            if (!released && elapsed >= releaseAtMs)
            {
                released = true;
                Blast();
            }
            return elapsed < durationMs;
        }

        void Blast()
        {
            var from = entity.Pos.XYZ.Add(0, entity.LocalEyePos.Y * 0.85, 0);
            var to = targetEntity.Pos.XYZ.Add(0, targetEntity.SelectionBox.Y2 / 2, 0);
            var dir = to - from;
            double len = dir.Length();
            if (len < 0.01) return;
            var n = dir / len;

            // Rings of golden light along the path of the shockwave.
            int rings = (int)Math.Max(3, len / 1.2);
            for (int i = 1; i <= rings; i++)
            {
                var p = from + n * (len * i / rings);
                var props = new SimpleParticleProperties(
                    8, 12, ColorUtil.ToRgba(220, 255, 236, 150),
                    p.AddCopy(-0.25, -0.25, -0.25), p.AddCopy(0.25, 0.25, 0.25),
                    new Vec3f((float)n.X * 0.6f - 0.4f, -0.4f, (float)n.Z * 0.6f - 0.4f),
                    new Vec3f((float)n.X * 0.6f + 0.4f, 0.4f, (float)n.Z * 0.6f + 0.4f),
                    0.5f, 0f, 0.3f, 0.6f, EnumParticleModel.Quad);
                props.VertexFlags = 220 & VertexFlags.GlowLevelBitMask;
                props.SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 0.8f);
                props.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -200);
                entity.World.SpawnParticles(props);
            }
            entity.World.PlaySoundAt(new AssetLocation("game:sounds/effect/swoosh"), to.X, to.Y, to.Z, null, true, 24, 1f);

            targetEntity.ReceiveDamage(new DamageSource
            {
                Source = EnumDamageSource.Entity,
                SourceEntity = entity,
                Type = EnumDamageType.BluntAttack,
                DamageTier = damageTier,
                KnockbackStrength = knockback
            }, damage * GlobalConstants.CreatureDamageModifier);
        }
    }
}
