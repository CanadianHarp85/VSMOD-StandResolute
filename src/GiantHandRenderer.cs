using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// When the player's stability gear is fully golden, a giant golden hand rises on the horizon.
    /// It slowly circles the player far away, the way the Thunderlord does, flexes its fingers,
    /// and now and then lightning strikes beside it. Client only; nothing here touches the world.
    /// </summary>
    public class GiantHandRenderer : IRenderer, ITexPositionSource
    {
        static readonly AssetLocation ShapeLoc = new AssetLocation("standresolute", "shapes/entity/gianthand.json");
        static readonly AssetLocation TexLoc = new AssetLocation("standresolute", "entity/gianthand");

        readonly ICoreClientAPI capi;
        AnimationUtil anim;
        readonly Vec3d handPos = new Vec3d();
        TextureAtlasPosition texPos;
        float raise;
        double accum;
        float lightningCooldown = 8f;
        bool failed;

        public double RenderOrder => 1.0;
        public int RenderRange => 9999;

        public TextureAtlasPosition this[string textureCode] => texPos;
        public Size2i AtlasSize => capi.EntityTextureAtlas.Size;

        public GiantHandRenderer(ICoreClientAPI capi)
        {
            this.capi = capi;
            accum = capi.World.Rand.NextDouble() * 1000;
            capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "standresolute-gianthand");
        }

        bool Init()
        {
            if (anim != null) return true;
            if (failed) return false;
            try
            {
                var shape = Shape.TryGet(capi, ShapeLoc);
                if (shape == null) { failed = true; capi.Logger.Warning("[standresolute] Giant hand shape missing."); return false; }

                var ctex = new CompositeTexture(TexLoc);
                ctex.Bake(capi.Assets);
                int subId = 0;
                capi.EntityTextureAtlas.GetOrInsertTexture(ctex.Baked.TextureFilenames[0], out subId, out texPos, null, 0f);
                if (texPos == null) { failed = true; return false; }

                anim = new AnimationUtil(capi, handPos, 0);
                anim.InitializeShapeAndAnimator("standresolute-gianthand", shape, this, null, out _);
                anim.StartAnimation(new AnimationMetaData { Code = "flex", Animation = "flex", AnimationSpeed = 0.12f, BlendMode = EnumAnimationBlendMode.Add }.Init());
                anim.renderer.ScaleX = anim.renderer.ScaleY = anim.renderer.ScaleZ = 30f;
                anim.renderer.LightAffected = false;
                anim.renderer.StabilityAffected = false;
                anim.renderer.FogAffectedness = 0.25f;
                anim.renderer.ShouldRender = false;
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                capi.Logger.Warning("[standresolute] Giant hand disabled: {0}", e.Message);
                return false;
            }
        }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            if (capi.IsGamePaused) return;
            var pe = capi.World.Player?.Entity;
            if (pe == null) return;
            if (!StandResoluteMod.Config.GiantHandEnabled && anim == null) return;

            float gold = pe.WatchedAttributes.GetFloat(ResoluteRiftSystem.GoldenAttr, 0);
            float target = StandResoluteMod.Config.GiantHandEnabled && gold >= 0.999f ? 1f : 0f;
            raise += (target - raise) * Math.Min(1f, dt / 6f);
            if (raise < 0.005f && target == 0)
            {
                if (anim?.renderer != null) anim.renderer.ShouldRender = false;
                return;
            }
            if (!Init()) return;

            // Circle the player far away, slowly, like the Thunderlord.
            accum = (accum + dt / 60.0 * 0.9) % 100000;
            double dist = 650;
            handPos.X = pe.Pos.X + Math.Sin(accum) * dist;
            handPos.Z = pe.Pos.Z + Math.Cos(accum) * dist;
            // Rise out of the ground as it fades in.
            handPos.Y = capi.World.SeaLevel + 110 - (1 - raise) * 200;

            // Palm faces the player.
            float yawToPlayer = (float)Math.Atan2(pe.Pos.X - handPos.X, pe.Pos.Z - handPos.Z);
            anim.renderer.rotationDeg.Y = yawToPlayer * GameMath.RAD2DEG;
            anim.renderer.renderColor.Set(1f, 0.92f, 0.62f, Math.Min(1f, raise * 1.5f));
            anim.renderer.ShouldRender = raise > 0.01f;

            if (raise > 0.7f) MaybeLightning(dt);
        }

        void MaybeLightning(float dt)
        {
            lightningCooldown -= dt;
            if (lightningCooldown > 0) return;
            var rand = capi.World.Rand;
            lightningCooldown = 6f + (float)rand.NextDouble() * 14f;

            var weather = capi.ModLoader.GetModSystem<WeatherSystemClient>();
            var sim = weather?.simLightning;
            if (sim == null) return;
            try
            {
                // strikes down right beside the hand's fingers
                double a = rand.NextDouble() * GameMath.TWOPI;
                var at = new Vec3d(handPos.X + Math.Sin(a) * (20 + rand.NextDouble() * 30), 0, handPos.Z + Math.Cos(a) * (20 + rand.NextDouble() * 30));
                var flash = new LightningFlash(weather, capi, null, at);
                flash.ClientInit();
                sim.lightningFlashes.Add(flash);
                var pe = capi.World.Player.Entity;
                capi.World.PlaySoundAt(new AssetLocation("game:sounds/weather/lightning-distant"), pe.Pos.X, pe.Pos.Y, pe.Pos.Z, null, EnumSoundType.Weather, 1f, 32f, 0.35f);
            }
            catch (Exception e)
            {
                capi.Logger.Debug("[standresolute] giant hand lightning failed: {0}", e.Message);
            }
        }

        public void Dispose()
        {
            anim?.Dispose();
            anim = null;
        }
    }
}
