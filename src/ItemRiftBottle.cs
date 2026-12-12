using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// Enlightened Bottle. Empty: use near a rift to bottle it. Filled: use on a block to release the rift there.
    /// Released rifts are kept alive by RiftBottleSystem until bottled again.
    /// </summary>
    public class ItemRiftBottle : Item
    {
        bool IsFilled => Variant["state"] != "empty";
        bool IsResolute => Variant["state"] == "resolute";
        bool IsSanzu => Variant["state"] == "sanzu";

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent) return;
            var plr = (byEntity as EntityPlayer)?.Player;
            if (plr == null) return;

            if (IsFilled)
            {
                if (blockSel?.Position == null || blockSel.Face == null) return;
                var blocks = byEntity.World.BlockAccessor;
                var target = blockSel.Position.AddCopy(blockSel.Face);
                if (target.dimension != byEntity.Pos.Dimension || !IsReleaseSite(blocks, blockSel.Position) ||
                    !IsReleaseSite(blocks, target)) return;
                // RetroTale owns installation; do not release a Sanzu Rift onto its platform.
                var clicked = blocks.GetBlock(blockSel.Position)?.Code;
                if (IsSanzu && clicked?.Domain == "retrotale" && clicked.Path.StartsWith("dynamictransplanar", StringComparison.Ordinal)) return;
                if (!byEntity.World.Claims.TryAccess(plr, target, EnumBlockAccessFlags.BuildOrBreak)) return;
                if (!byEntity.World.Claims.TryAccess(plr, blockSel.Position, EnumBlockAccessFlags.BuildOrBreak)) return;
                handling = EnumHandHandling.PreventDefault;
                if (api.Side == EnumAppSide.Server) Release(slot, plr as IServerPlayer, blockSel);
                return;
            }

            var rifts = api.ModLoader.GetModSystem<ModSystemRifts>();
            Rift nearest = FindRift(rifts, byEntity);
            var resolute = FindResoluteRift(byEntity);
            var eyePos = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos);
            if (resolute != null && (nearest == null || resolute.Pos.XYZ.Add(0, 1.6, 0).DistanceTo(eyePos) < nearest.Position.DistanceTo(eyePos)))
            {
                handling = EnumHandHandling.PreventDefault;
                if (api.Side == EnumAppSide.Server) CaptureResolute(slot, plr as IServerPlayer, resolute);
                return;
            }
            if (nearest == null)
            {
                if (api is ICoreClientAPI capi) capi.TriggerIngameError(this, "norift", Lang.Get("standresolute:ingameerror-norift"));
                return;
            }
            handling = EnumHandHandling.PreventDefault;
            if (api.Side == EnumAppSide.Server) Capture(slot, plr as IServerPlayer, rifts, nearest);
        }

        static bool IsReleaseSite(IBlockAccessor blocks, BlockPos site) =>
            site.Y >= 0 && site.Y < blocks.MapSizeY && blocks.IsValidPos(site) &&
            blocks.GetChunkAtBlockPos(site) != null;

        static float ReadSize(ItemStack stack, float fallback)
        {
            float size = stack.Attributes.GetFloat("riftSize", fallback);
            return float.IsFinite(size) && size > 0 ? size : fallback;
        }

        Rift FindRift(ModSystemRifts rifts, EntityAgent byEntity)
        {
            if (rifts?.riftsById == null) return null;
            var eye = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos);
            float reach = StandResoluteMod.Config.BottleReachBlocks;
            return rifts.riftsById.Values
                .Where(r => float.IsFinite(r.Size) && r.Size > 0 && r.Position != null &&
                    r.Position.DistanceTo(eye) <= reach + r.Size / 2 &&
                    new BlockPos(0).SetAndCorrectDimension(r.Position).dimension == byEntity.Pos.Dimension)
                .OrderBy(r => r.Position.DistanceTo(eye))
                .FirstOrDefault();
        }

        EntityResoluteRift FindResoluteRift(EntityAgent byEntity)
        {
            var eye = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos);
            float reach = StandResoluteMod.Config.BottleReachBlocks + 1.3f;
            return api.World.GetEntitiesAround(eye, reach + 2, reach + 2, e => e is EntityResoluteRift && e.Alive)
                .Cast<EntityResoluteRift>()
                .Where(r => r.Pos.Dimension == byEntity.Pos.Dimension && r.Pos.XYZ.Add(0, 1.6, 0).DistanceTo(eye) <= reach)
                .OrderBy(r => r.Pos.XYZ.Add(0, 1.6, 0).DistanceTo(eye))
                .FirstOrDefault();
        }

        void GiveFilled(ItemSlot slot, IServerPlayer plr, ItemStack filled)
        {
            slot.TakeOut(1);
            slot.MarkDirty();
            if (slot.Empty) { slot.Itemstack = filled; slot.MarkDirty(); }
            else if (!plr.Entity.TryGiveItemStack(filled)) api.World.SpawnItemEntity(filled, plr.Entity.Pos.XYZ);
        }

        void CaptureResolute(ItemSlot slot, IServerPlayer plr, EntityResoluteRift rift)
        {
            var world = api.World;
            var filledItem = world.GetItem(CodeWithVariant("state", rift.IsSanzu ? "sanzu" : "resolute"));
            if (filledItem == null) return;
            var filled = new ItemStack(filledItem);
            filled.Attributes.SetFloat("riftSize", rift.RiftSize);
            var at = rift.Pos.XYZ.Add(0, 1.6, 0);
            if (!world.Claims.TryAccess(plr, rift.Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak)) return;
            rift.Die(EnumDespawnReason.Expire);
            GiveFilled(slot, plr, filled);
            world.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-breakdimension"), at.X, at.Y, at.Z, null, false, 32, 1f);
            SpawnSwirl(world, at, plr.Entity.Pos.XYZ.Add(0, 1.2, 0));
        }

        void Capture(ItemSlot slot, IServerPlayer plr, ModSystemRifts rifts, Rift rift)
        {
            var world = api.World;
            var filledItem = world.GetItem(CodeWithVariant("state", "rift"));
            if (filledItem == null) return;
            var site = new BlockPos(0).SetAndCorrectDimension(rift.Position);
            if (!world.Claims.TryAccess(plr, site, EnumBlockAccessFlags.BuildOrBreak)) return;
            rifts.riftsById.Remove(rift.RiftId);
            api.ModLoader.GetModSystem<RiftBottleSystem>()?.Forget(rift.RiftId);
            rifts.BroadCastRifts();
            var filled = new ItemStack(filledItem);
            filled.Attributes.SetFloat("riftSize", Math.Max(1f, rift.Size));

            slot.TakeOut(1);
            slot.MarkDirty();
            if (slot.Empty) { slot.Itemstack = filled; slot.MarkDirty(); }
            else if (!plr.Entity.TryGiveItemStack(filled)) world.SpawnItemEntity(filled, plr.Entity.Pos.XYZ);

            world.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-breakdimension"), rift.Position.X, rift.Position.Y, rift.Position.Z, null, false, 32, 1f);
            SpawnSwirl(world, rift.Position, plr.Entity.Pos.XYZ.Add(0, 1.2, 0));
        }

        void Release(ItemSlot slot, IServerPlayer plr, BlockSelection blockSel)
        {
            var world = api.World;
            if (IsResolute || IsSanzu)
            {
                var rs = api.ModLoader.GetModSystem<ResoluteRiftSystem>();
                var abp = blockSel.Position.AddCopy(blockSel.Face);
                var rpos = new Vec3d(abp.X + 0.5, abp.Y, abp.Z + 0.5);
                var released = rs?.Spawn(rpos, abp.dimension, 0, ReadSize(slot.Itemstack, 1f), IsSanzu);
                if (released == null) return;
                var empty = world.GetItem(CodeWithVariant("state", "empty"));
                slot.Itemstack = empty != null ? new ItemStack(empty) : null;
                slot.MarkDirty();
                SpawnSwirl(world, plr.Entity.Pos.XYZ.Add(0, 1.2, 0), released.Pos.XYZ.AddCopy(0, 1.6, 0));
                return;
            }
            var rifts = api.ModLoader.GetModSystem<ModSystemRifts>();
            var bottles = api.ModLoader.GetModSystem<RiftBottleSystem>();
            if (rifts == null || bottles == null) return;
            float size = ReadSize(slot.Itemstack, 3f);

            var bp = blockSel.Position.AddCopy(blockSel.Face);
            var pos = new Vec3d(bp.X + 0.5, bp.InternalY + size / 2 + 0.2, bp.Z + 0.5);
            // Ordered fusion: a released Rusted Rift on the exact block containing a placed Resolute Rift.
            var match = world.GetEntitiesAround(new Vec3d(bp.X + 0.5, bp.InternalY + 1.6, bp.Z + 0.5), 3, 4,
                e => e is EntityResoluteRift rr && rr.Alive && !rr.IsSanzu &&
                    rr.Pos.Dimension == bp.dimension && rr.Pos.AsBlockPos.Equals(bp) &&
                    rr.WatchedAttributes.GetInt(ResoluteStormSystem.StormIdAttr, 0) == 0)
                .OfType<EntityResoluteRift>().FirstOrDefault();
            if (match != null && RiftFusionRules.TryFuse(RiftKind.Resolute, RiftKind.Rusted, out _))
            {
                var rs = api.ModLoader.GetModSystem<ResoluteRiftSystem>();
                var empty = world.GetItem(CodeWithVariant("state", "empty"));
                if (empty == null || rs == null) return;
                var fused = rs.Spawn(new Vec3d(bp.X + 0.5, bp.Y, bp.Z + 0.5), bp.dimension, 0, match.RiftSize, true);
                if (fused == null) return;
                match.Die(EnumDespawnReason.Expire);
                slot.Itemstack = new ItemStack(empty);
                slot.MarkDirty();
                FusionFlash(world, fused.Pos.XYZ.Add(0, 1.6, 0));
                return;
            }
            var rift = new Rift
            {
                RiftId = bottles.AllocateRiftId(),
                Position = pos,
                Size = size,
                Visible = true,
                SpawnedTotalHours = world.Calendar.TotalHours,
                DieAtTotalHours = world.Calendar.TotalHours + RiftBottleSystem.KeepAliveHours
            };
            rifts.riftsById[rift.RiftId] = rift;
            bottles.Remember(rift);
            rifts.BroadCastRifts();

            var emptyItem = world.GetItem(CodeWithVariant("state", "empty"));
            slot.Itemstack = emptyItem != null ? new ItemStack(emptyItem) : null;
            slot.MarkDirty();

            world.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-active"), pos.X, pos.Y, pos.Z, null, false, 32, 1f);
            SpawnSwirl(world, plr.Entity.Pos.XYZ.Add(0, 1.2, 0), pos);
        }

        // Non-destructive lightning-shaped particle arcs and thunder sound. Actual weather lightning
        // would damage nearby players/blocks and is not needed for the fusion ritual.
        static void FusionFlash(IWorldAccessor world, Vec3d center)
        {
            world.PlaySoundAt(new AssetLocation("game:sounds/weather/lightning-verynear"), center.X, center.Y, center.Z, null, false, 64, 0.8f);
            for (int arm = 0; arm < 6; arm++)
            {
                double angle = arm * GameMath.TWOPI / 6;
                for (int step = 0; step <= 20; step++)
                {
                    double t = step / 20.0;
                    double jitter = Math.Sin(step * 2.7 + arm) * 0.2;
                    var p = center.AddCopy(Math.Cos(angle) * t * 3 + jitter, t * 4, Math.Sin(angle) * t * 3 - jitter);
                    int color = arm % 2 == 0 ? ColorUtil.ToRgba(255, 255, 220, 100) : ColorUtil.ToRgba(255, 220, 235, 255);
                    var particles = new SimpleParticleProperties(2, 3, color, p, p,
                        new Vec3f(-0.05f, -0.05f, -0.05f), new Vec3f(0.05f, 0.05f, 0.05f),
                        0.6f, 0f, 0.15f, 0.3f, EnumParticleModel.Quad);
                    particles.VertexFlags = 255 & VertexFlags.GlowLevelBitMask;
                    world.SpawnParticles(particles);
                }
            }
        }

        static void SpawnSwirl(IWorldAccessor world, Vec3d from, Vec3d to)
        {
            var d = to - from;
            var props = new SimpleParticleProperties(
                30, 40, ColorUtil.ToRgba(220, 255, 226, 110),
                from.AddCopy(-0.2, -0.2, -0.2), from.AddCopy(0.2, 0.2, 0.2),
                new Vec3f((float)d.X * 0.9f - 0.2f, (float)d.Y * 0.9f - 0.2f, (float)d.Z * 0.9f - 0.2f),
                new Vec3f((float)d.X * 0.9f + 0.2f, (float)d.Y * 0.9f + 0.2f, (float)d.Z * 0.9f + 0.2f),
                1f, 0f, 0.2f, 0.45f, EnumParticleModel.Quad);
            props.VertexFlags = 200 & VertexFlags.GlowLevelBitMask;
            world.SpawnParticles(props);
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            if (IsFilled && !IsResolute)
            {
                dsc.AppendLine(Lang.Get("standresolute:info-riftsize", ReadSize(inSlot.Itemstack, IsSanzu ? 1f : 3f)));
            }
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            return new WorldInteraction[]
            {
                new WorldInteraction
                {
                    ActionLangCode = IsFilled ? "standresolute:heldhelp-releaserift" : "standresolute:heldhelp-bottlerift",
                    MouseButton = EnumMouseButton.Right
                }
            }.Append(base.GetHeldInteractionHelp(inSlot));
        }
    }
}
