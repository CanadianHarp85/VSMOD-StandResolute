using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// Client side of "Valkoyev stare at the Thunderlord". The server marks a Valkoyev that should
    /// stare (a nearby player sees the Thunderlord and nothing is attacking). The Thunderlord only
    /// exists on each client, so the client turns the Valkoyev toward where it sees it and now and
    /// then plays a sonic blast toward it. The blasts are only for show and hit nothing.
    /// </summary>
    public class DaveStare
    {
        readonly ICoreClientAPI capi;
        object gearRenderer;
        FieldInfo fTripodPos, fRaisey;
        bool lookedUp;

        public DaveStare(ICoreClientAPI capi)
        {
            this.capi = capi;
            capi.Event.RegisterGameTickListener(OnTick, 30);
        }

        bool TryGetDave(out Vec3d pos)
        {
            pos = null;
            if (!lookedUp)
            {
                lookedUp = true;
                try
                {
                    var tse = capi.ModLoader.GetModSystem<TemporalStabilityEffects>();
                    gearRenderer = tse == null ? null : AccessTools.Field(typeof(TemporalStabilityEffects), "renderer")?.GetValue(tse);
                    fTripodPos = AccessTools.Field(typeof(GearRenderer), "tripodPos");
                    fRaisey = AccessTools.Field(typeof(GearRenderer), "raiseyRelTripod");
                }
                catch (Exception e)
                {
                    capi.Logger.Debug("[standresolute] Thunderlord lookup failed: {0}", e.Message);
                }
            }
            if (gearRenderer == null)
            {
                // The renderer is made once the player is ready; look again later.
                lookedUp = false;
                return false;
            }
            if (fTripodPos == null || fRaisey == null) return false;
            float raisey = (float)fRaisey.GetValue(gearRenderer);
            if (raisey < 0.05f) return false;
            pos = fTripodPos.GetValue(gearRenderer) as Vec3d;
            return pos != null;
        }

        void OnTick(float dt)
        {
            var pe = capi.World.Player?.Entity;
            if (pe == null || !StandResoluteMod.Config.ValkoyevStareAtThunderlord) return;
            if (!TryGetDave(out var dave)) return;

            foreach (var e in capi.World.GetEntitiesAround(pe.Pos.XYZ, 64, 48, e => e is EntityValkoyev && e.Alive))
            {
                var v = (EntityValkoyev)e;
                if (!v.WatchedAttributes.GetBool(EntityValkoyev.DaveStareAttr)) continue;

                float yaw = (float)Math.Atan2(dave.X - v.Pos.X, dave.Z - v.Pos.Z);
                // head tilted up toward the giant
                double horiz = Math.Sqrt((dave.X - v.Pos.X) * (dave.X - v.Pos.X) + (dave.Z - v.Pos.Z) * (dave.Z - v.Pos.Z));
                float pitch = (float)Math.Atan2(dave.Y + 250 - v.Pos.Y, horiz);
                var ip = v.GetBehavior<EntityBehaviorInterpolatePosition>();
                if (ip != null)
                {
                    // The interpolator sets the rendered angles every frame; aim its targets instead.
                    ip.targetYaw = yaw; ip.targetBodyYaw = yaw; ip.targetHeadYaw = yaw;
                    ip.targetHeadPitch = GameMath.Clamp(pitch, 0, 0.6f);
                }
                else
                {
                    v.Pos.Yaw = yaw; v.BodyYaw = yaw;
                }

                v.ClientBlastTimer -= dt;
                if (v.ClientBlastTimer <= 0)
                {
                    v.ClientBlastTimer = 10f + (float)capi.World.Rand.NextDouble() * 15f;
                    VainBlast(v, dave);
                }
            }
        }

        void VainBlast(EntityValkoyev v, Vec3d dave)
        {
            v.AnimManager?.StartAnimation(new AnimationMetaData { Code = "standresolute-vainblast", Animation = "rage", AnimationSpeed = 1.6f }.Init());
            capi.Event.RegisterCallback(_ => v.AnimManager?.StopAnimation("standresolute-vainblast"), 1100);
            capi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/deepbell"), v.Pos.X, v.Pos.Y, v.Pos.Z, null, false, 48, 0.5f);

            capi.Event.RegisterCallback(_ =>
            {
                if (!v.Alive) return;
                var from = v.Pos.XYZ.Add(0, v.LocalEyePos.Y * 0.85, 0);
                var to = new Vec3d(dave.X, dave.Y + 250, dave.Z);
                var dir = to - from;
                double len = dir.Length();
                if (len < 1) return;
                var n = dir / len;
                // Rings of light that fade out long before they reach it.
                for (int i = 1; i <= 24; i++)
                {
                    var p = from + n * (i * 1.6);
                    float fade = 1 - i / 26f;
                    var props = new SimpleParticleProperties(
                        6 * fade, 10 * fade, ColorUtil.ToRgba((int)(220 * fade), 255, 236, 150),
                        p.AddCopy(-0.3, -0.3, -0.3), p.AddCopy(0.3, 0.3, 0.3),
                        new Vec3f((float)n.X * 2f - 0.4f, (float)n.Y * 2f - 0.4f, (float)n.Z * 2f - 0.4f),
                        new Vec3f((float)n.X * 2f + 0.4f, (float)n.Y * 2f + 0.4f, (float)n.Z * 2f + 0.4f),
                        0.7f, 0f, 0.3f, 0.7f, EnumParticleModel.Quad);
                    props.VertexFlags = 220 & VertexFlags.GlowLevelBitMask;
                    props.SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1f);
                    props.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -180);
                    capi.World.SpawnParticles(props);
                }
                capi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/swoosh"), from.X, from.Y, from.Z, null, true, 32, 0.7f);
            }, 550);
        }
    }
}
