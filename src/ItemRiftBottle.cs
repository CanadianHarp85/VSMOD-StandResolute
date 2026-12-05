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
        bool IsFilled => Variant["state"] == "rift";

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent) return;
            var plr = (byEntity as EntityPlayer)?.Player;
            if (plr == null) return;

            if (IsFilled)
            {
                if (blockSel == null) return;
                if (!byEntity.World.Claims.TryAccess(plr, blockSel.Position, EnumBlockAccessFlags.BuildOrBreak)) return;
                handling = EnumHandHandling.PreventDefault;
                if (api.Side == EnumAppSide.Server) Release(slot, plr as IServerPlayer, blockSel);
                return;
            }

            var rifts = api.ModLoader.GetModSystem<ModSystemRifts>();
            Rift nearest = FindRift(rifts, byEntity);
            if (nearest == null)
            {
                if (api is ICoreClientAPI capi) capi.TriggerIngameError(this, "norift", Lang.Get("standresolute:ingameerror-norift"));
                return;
            }
            handling = EnumHandHandling.PreventDefault;
            if (api.Side == EnumAppSide.Server) Capture(slot, plr as IServerPlayer, rifts, nearest);
        }

        Rift FindRift(ModSystemRifts rifts, EntityAgent byEntity)
        {
            if (rifts?.riftsById == null) return null;
            var eye = byEntity.Pos.XYZ.Add(byEntity.LocalEyePos);
            float reach = StandResoluteMod.Config.BottleReachBlocks;
            return rifts.riftsById.Values
                .Where(r => r.Size > 0 && r.Position != null && r.Position.DistanceTo(eye) <= reach + r.Size / 2)
                .OrderBy(r => r.Position.DistanceTo(eye))
                .FirstOrDefault();
        }

        void Capture(ItemSlot slot, IServerPlayer plr, ModSystemRifts rifts, Rift rift)
        {
            var world = api.World;
            rifts.riftsById.Remove(rift.RiftId);
            api.ModLoader.GetModSystem<RiftBottleSystem>()?.Forget(rift.RiftId);
            rifts.BroadCastRifts();

            var filledItem = world.GetItem(CodeWithVariant("state", "rift"));
            if (filledItem == null) return;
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
            var rifts = api.ModLoader.GetModSystem<ModSystemRifts>();
            if (rifts == null) return;
            float size = slot.Itemstack.Attributes.GetFloat("riftSize", 3f);

            var bp = blockSel.Position.AddCopy(blockSel.Face);
            var pos = new Vec3d(bp.X + 0.5, bp.InternalY + size / 2 + 0.2, bp.Z + 0.5);
            var rift = new Rift
            {
                RiftId = rifts.NextRiftId,
                Position = pos,
                Size = size,
                SpawnedTotalHours = world.Calendar.TotalHours,
                DieAtTotalHours = world.Calendar.TotalHours + RiftBottleSystem.KeepAliveHours
            };
            rifts.riftsById[rift.RiftId] = rift;
            api.ModLoader.GetModSystem<RiftBottleSystem>()?.Remember(rift);
            rifts.BroadCastRifts();

            var emptyItem = world.GetItem(CodeWithVariant("state", "empty"));
            slot.Itemstack = emptyItem != null ? new ItemStack(emptyItem) : null;
            slot.MarkDirty();

            world.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-active"), pos.X, pos.Y, pos.Z, null, false, 32, 1f);
            SpawnSwirl(world, plr.Entity.Pos.XYZ.Add(0, 1.2, 0), pos);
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
            if (IsFilled)
            {
                dsc.AppendLine(Lang.Get("standresolute:info-riftsize", inSlot.Itemstack.Attributes.GetFloat("riftSize", 3f)));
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
