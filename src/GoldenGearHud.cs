using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace StandResolute
{
    /// <summary>
    /// Paints a golden copy of the temporal stability gear (above the hotbar) on top of the vanilla
    /// gear, filled from the bottom up to the player's golden level. Runs right after the hotbar draws its gear
    /// (Harmony postfix), so it turns with it and sits under the hotbar like the real one.
    /// </summary>
    public static class GoldenGearHud
    {
        const string HarmonyId = "standresolute.goldengear";
        static Harmony harmony;
        static ICoreClientAPI capi;
        static FieldInfo fGearTexture, fGearPosition, fDialogBounds;
        static LoadedTexture goldTex;
        static int goldTexSize;
        static bool failed;

        public static void Start(ICoreClientAPI api)
        {
            capi = api;
            try
            {
                var hudType = AccessTools.TypeByName("Vintagestory.Client.NoObf.HudHotbar");
                var target = hudType == null ? null : AccessTools.Method(hudType, "renderGear");
                fGearTexture = hudType == null ? null : AccessTools.Field(hudType, "gearTexture");
                fGearPosition = hudType == null ? null : AccessTools.Field(hudType, "gearPosition");
                fDialogBounds = hudType == null ? null : AccessTools.Field(hudType, "dialogBounds");
                if (target == null || fGearTexture == null || fGearPosition == null || fDialogBounds == null)
                {
                    api.Logger.Warning("[standresolute] Hotbar gear not found; the golden stability gear is disabled.");
                    return;
                }
                harmony = new Harmony(HarmonyId);
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(GoldenGearHud), nameof(Postfix)));
            }
            catch (Exception e)
            {
                api.Logger.Warning("[standresolute] Could not hook the stability gear: {0}", e.Message);
            }
        }

        public static void Stop()
        {
            try { harmony?.UnpatchAll(HarmonyId); } catch { }
            harmony = null;
            goldTex?.Dispose();
            goldTex = null;
            capi = null;
        }

        public static void Postfix(object __instance)
        {
            if (failed || capi == null) return;
            try
            {
                Render(__instance);
            }
            catch (Exception e)
            {
                failed = true;
                capi.Logger.Warning("[standresolute] Golden gear disabled after an error: {0}", e);
            }
        }

        static void Render(object hud)
        {
            var pe = capi.World.Player?.Entity;
            if (pe == null) return;
            float gold = pe.WatchedAttributes.GetFloat(ResoluteRiftSystem.GoldenAttr, 0);
            if (gold <= 0.01f) return;
            // Hover text: gold counts as stability above 100%, up to 200% when fully golden.
            try
            {
                var hover = (hud as GuiDialog)?.Composers["hotbar"]?.GetHoverText("tempStabHoverText");
                // Vanilla rewrites the text every frame, so ours must too while it's shown.
                if (hover != null && hover.IsNowShown) hover.SetNewText((int)(100 + GameMath.Clamp(gold, 0, 1) * 100) + "%");
            }
            catch { }

            var vanillaTex = fGearTexture.GetValue(hud) as LoadedTexture;
            var bounds = fDialogBounds.GetValue(hud) as ElementBounds;
            if (vanillaTex == null || bounds == null) return;
            double gearPosition = (double)fGearPosition.GetValue(hud);

            int w = vanillaTex.Width, h = vanillaTex.Height;
            if (goldTex == null || goldTexSize != w)
            {
                goldTex?.Dispose();
                goldTexSize = w;
                int size = w - 10;
                goldTex = capi.Gui.Icons.GenTexture(w, h, (ctx, surface) =>
                {
                    capi.Gui.Icons.DrawVSGear(ctx, surface, 5, 5, size, size, new double[] { 0.98, 0.78, 0.22, 1 });
                    // brighter inner gear for a polished look
                    int inset = (int)(size * 0.12);
                    capi.Gui.Icons.DrawVSGear(ctx, surface, 5 + inset, 5 + inset, size - inset * 2, size - inset * 2, new double[] { 1, 0.9, 0.5, 0.55 });
                });
            }

            float frameW = capi.Render.FrameWidth, frameH = capi.Render.FrameHeight;
            float shadeY = (float)(frameH - bounds.OuterHeight + GuiElement.scaled(15));
            float topY = shadeY - h + h * 0.45f;
            float cx = frameW / 2f - 1f;
            float cy = topY + h / 2f;

            float t = capi.ElapsedMilliseconds / 1000f;
            float wobble = (GameMath.Sin(t / 50f) + (GameMath.Sin(t / 5f) * 0.5f + GameMath.Sin(t) * 3f + GameMath.Sin(t / 2f) * 1.5f) / 20f) / 2f;
            float angle = wobble / 2f + (float)gearPosition + GlobalConstants.GuiGearRotJitter;

            // Only the part above the hotbar shows, like the vanilla gear.
            int clipBottom = (int)(shadeY + GuiElement.scaled(4));
            var render = capi.Render;
            // Gold rises from the hotbar up through the visible gear as the level grows (0..1), so progress shows.
            float g = GameMath.Clamp(gold, 0, 1);
            float fillTop = clipBottom - g * (clipBottom - topY);
            int fillHeight = Math.Max(1, (int)(clipBottom - fillTop));
            render.GlScissor(0, (int)(frameH - clipBottom), (int)frameW, fillHeight);
            render.GlScissorFlag(true);
            render.GlPushMatrix();
            render.GlTranslate(cx, cy, 0);
            render.GlRotate(angle * GameMath.RAD2DEG, 0, 0, 1);
            render.Render2DTexture(goldTex.TextureId, -w / 2f, -h / 2f, w, h, -199f, new Vec4f(1, 1, 1, 0.95f));
            render.GlPopMatrix();
            render.GlScissorFlag(false);
        }
    }
}
