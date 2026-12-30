using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>Draws one giant hand for every nearby player who carries the hand attribute, and lifts the own player with it.</summary>
    public class HandCarryRenderer : IRenderer, ITexPositionSource
    {
        // One model pixel is 6/16 of a block: the palm is about 8 blocks wide.
        const float Scale = 6f;
        const double StartHeight = 90, StartAhead = 34, HoverHeight = 7;

        class Hand
        {
            public int Id, Dimension, Strikes;
            public float Time;
            public double Heading;
            public bool Grabbed;
            public readonly Vec3d Pos = new Vec3d();
            public AnimationUtil Anim;
            // own player only
            public Vec3d HeldFrom;
            public double HeldTime;
        }

        readonly ICoreClientAPI capi;
        readonly Dictionary<long, Hand> hands = new Dictionary<long, Hand>();
        TextureAtlasPosition texPos;
        bool failed;

        public double RenderOrder => 1.0;   // after the camera has moved
        public int RenderRange => 9999;
        public TextureAtlasPosition this[string textureCode] => texPos;
        public Size2i AtlasSize => capi.EntityTextureAtlas.Size;

        public HandCarryRenderer(ICoreClientAPI capi)
        {
            this.capi = capi;
            capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "standresolute-handcarry");
        }

        /// <summary>Where the own player is held, or null while they can still walk.</summary>
        internal Vec3d HoldOwnPlayer(Entity entity, float dt)
        {
            if (!hands.TryGetValue(entity.EntityId, out var hand) || hand.Time < HandCarrySystem.GrabAt ||
                entity.Pos.Dimension != hand.Dimension) return null;
            if (hand.HeldFrom == null)
            {
                hand.HeldFrom = new Vec3d(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
                hand.HeldTime = hand.Time;
            }
            hand.HeldTime += dt;
            return new Vec3d(hand.HeldFrom.X, hand.HeldFrom.Y + HandCarrySystem.LiftAtTime(hand.HeldTime), hand.HeldFrom.Z);
        }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            var own = capi.World.Player?.Entity;
            if (capi.IsGamePaused || own == null) return;

            foreach (var plr in capi.World.AllOnlinePlayers)
            {
                var e = plr.Entity;
                int id = e?.WatchedAttributes.GetInt(HandCarrySystem.CarryAttr, 0) ?? 0;
                if (id == 0 || hands.TryGetValue(e.EntityId, out var known) && known.Id == id) continue;
                if (known != null) Remove(e.EntityId);
                hands[e.EntityId] = Create(e, id);
            }

            foreach (var (entityId, hand) in hands.ToArray())
            {
                var e = capi.World.GetEntityById(entityId);
                if (e == null || !HandCarrySystem.IsCarried(e) || e.Pos.Dimension != hand.Dimension)
                {
                    // Keep the entry of a player who has just arrived elsewhere but whose attribute isn't cleared yet.
                    if (e != null && HandCarrySystem.IsCarried(e)) { if (hand.Anim != null) hand.Anim.renderer.ShouldRender = false; }
                    else Remove(entityId);
                    continue;
                }
                Update(e, hand, dt, e == own);
            }
        }

        Hand Create(Entity e, int id)
        {
            var view = e.Pos.GetViewVector();
            // The palm comes up behind the player and the fingers close in front, so they can look out on the way up.
            var hand = new Hand { Id = id, Dimension = e.Pos.Dimension, Heading = Math.Atan2(view.X, view.Z) };
            hand.Pos.Set(e.Pos.X, e.Pos.InternalY + StartHeight, e.Pos.Z);
            if (failed) return hand;
            try
            {
                var shape = Shape.TryGet(capi, new AssetLocation("standresolute", "shapes/entity/handcarry.json"));
                if (texPos == null)
                {
                    var tex = new CompositeTexture(new AssetLocation("standresolute", "entity/gianthand"));
                    tex.Bake(capi.Assets);
                    capi.EntityTextureAtlas.GetOrInsertTexture(tex.Baked.TextureFilenames[0], out _, out texPos, null, 0f);
                }
                if (shape == null || texPos == null) throw new InvalidOperationException("model or texture missing");
                var anim = new AnimationUtil(capi, hand.Pos, 0);
                anim.InitializeShapeAndAnimator("standresolute-handcarry", shape, this, null, out _);
                anim.StartAnimation(new AnimationMetaData { Code = "open", Animation = "open", BlendMode = EnumAnimationBlendMode.Add }.Init());
                var r = anim.renderer;
                r.ScaleX = r.ScaleY = r.ScaleZ = Scale;
                r.LightAffected = false;
                r.StabilityAffected = false;
                r.FogAffectedness = 0.25f;
                r.renderColor.Set(1f, 0.92f, 0.62f, 1f);
                r.rotationDeg.Y = (float)(hand.Heading * GameMath.RAD2DEG);
                hand.Anim = anim;
            }
            catch (Exception error)
            {
                failed = true;
                capi.Logger.Warning("[standresolute] The carrying hand can't be drawn: {0}", error.Message);
            }
            Sound("game:sounds/effect/deepbell", e, 1f);
            return hand;
        }

        void Update(Entity e, Hand hand, float dt, bool own)
        {
            hand.Time += Math.Min(dt, 0.25f);
            float t = hand.Time;

            // The feet of the player, smoothed the same way the camera is for the own player.
            double x = e.Pos.X, y = e.Pos.InternalY, z = e.Pos.Z;
            if (own)
            {
                var self = (EntityPlayer)e;
                x = self.CameraPos.X - self.CameraPosOffset.X;
                y = self.CameraPos.Y - self.CameraPosOffset.Y;
                z = self.CameraPos.Z - self.CameraPosOffset.Z;
            }

            // Swoop down from the sky ahead, hover open over the player, then drop around them while closing.
            double far = 1 - GameMath.Clamp(t / HandCarrySystem.GrabAt, 0, 1);
            far = far * far * (3 - 2 * far);
            double close = GameMath.Clamp((t - HandCarrySystem.GrabAt) / (HandCarrySystem.LiftAt - HandCarrySystem.GrabAt), 0, 1);
            double above = far * (StartHeight - HoverHeight) + (1 - close) * HoverHeight - 0.3;
            // The renderer turns and scales around the middle of its block.
            hand.Pos.Set(x + Math.Sin(hand.Heading) * StartAhead * far - 0.5, y + above, z + Math.Cos(hand.Heading) * StartAhead * far - 0.5);

            if (!hand.Grabbed && t >= HandCarrySystem.GrabAt)
            {
                hand.Grabbed = true;
                // 30 frames at 30 per second, so this speed closes the fingers exactly when the lift begins.
                hand.Anim?.StartAnimation(new AnimationMetaData
                {
                    Code = "grab", Animation = "grab", AnimationSpeed = 1f / (HandCarrySystem.LiftAt - HandCarrySystem.GrabAt),
                    EaseInSpeed = 999f, EaseOutSpeed = 999f, BlendMode = EnumAnimationBlendMode.Add
                }.Init());
                Sound("game:sounds/effect/translocate-active", e, 1f);
                if (own) capi.World.AddCameraShake(0.6f);
            }
            if (hand.Anim?.renderer != null) hand.Anim.renderer.ShouldRender = true;

            // Lightning as it arrives, as it closes and on the way up.
            float[] strikes = { 0.3f, 1.3f, HandCarrySystem.GrabAt, HandCarrySystem.LiftAt + 1.2f, HandCarrySystem.Duration - 0.6f };
            if (hand.Strikes < strikes.Length && t >= strikes[hand.Strikes])
            {
                hand.Strikes++;
                Lightning(e);
            }
        }

        // Light and sound only, and never closer than 12 blocks: a real strike would hurt and burn.
        void Lightning(Entity e)
        {
            Sound("game:sounds/weather/lightning-verynear", e, 0.7f);
            var weather = capi.ModLoader.GetModSystem<WeatherSystemClient>();
            if (weather?.simLightning == null) return;
            try
            {
                var rand = capi.World.Rand;
                double a = rand.NextDouble() * GameMath.TWOPI, d = 12 + rand.NextDouble() * 10;
                var flash = new LightningFlash(weather, capi, null, new Vec3d(e.Pos.X + Math.Sin(a) * d, 0, e.Pos.Z + Math.Cos(a) * d));
                // The bolt is built from the ground up to the clouds, so build it in map height and then move it into the
                // player's dimension. The rain map isn't filled in for discs, so strike at the player's own height.
                flash.origin.Y = e.Pos.Y;
                flash.ClientInit();
                flash.origin.Y += e.Pos.DimensionYAdjustment;
                foreach (var light in flash.pointLights) light.Pos.Y += e.Pos.DimensionYAdjustment;
                weather.simLightning.lightningFlashes.Add(flash);
            }
            catch (Exception error)
            {
                capi.Logger.Debug("[standresolute] carrying hand lightning failed: {0}", error.Message);
            }
        }

        void Sound(string code, Entity e, float volume) =>
            capi.World.PlaySoundAt(new AssetLocation(code), e.Pos.X, e.Pos.InternalY, e.Pos.Z, null, false, 64, volume);

        void Remove(long entityId)
        {
            if (hands.Remove(entityId, out var hand)) hand.Anim?.Dispose();
        }

        public void Dispose()
        {
            capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
            foreach (var id in hands.Keys.ToArray()) Remove(id);
        }
    }
}
