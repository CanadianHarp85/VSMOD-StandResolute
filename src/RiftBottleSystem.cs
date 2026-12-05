using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// Keeps player-released rifts in place. Vanilla trims rifts when no player is near or when
    /// there are too many; we put ours back whenever a player is close enough to see them.
    /// </summary>
    public class RiftBottleSystem : ModSystem
    {
        public const double KeepAliveHours = 24 * 365 * 50;
        const string SaveKey = "standresolute-placedrifts";

        ICoreServerAPI sapi;
        ModSystemRifts rifts;
        Dictionary<int, Rift> placed = new Dictionary<int, Rift>();

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            rifts = api.ModLoader.GetModSystem<ModSystemRifts>();
            api.Event.SaveGameLoaded += () =>
            {
                try
                {
                    var bytes = api.WorldManager.SaveGame.GetData(SaveKey);
                    if (bytes != null) placed = SerializerUtil.Deserialize<Dictionary<int, Rift>>(bytes) ?? new Dictionary<int, Rift>();
                }
                catch (Exception e)
                {
                    api.Logger.Warning("[standresolute] Could not load placed rifts: {0}", e.Message);
                }
            };
            api.Event.GameWorldSave += () => api.WorldManager.SaveGame.StoreData(SaveKey, SerializerUtil.Serialize(placed));
            api.Event.RegisterGameTickListener(Maintain, 2000, 1000);
        }

        public void Remember(Rift rift) => placed[rift.RiftId] = rift;
        public void Forget(int riftId) => placed.Remove(riftId);

        void Maintain(float dt)
        {
            if (rifts == null || placed.Count == 0) return;
            double now = sapi.World.Calendar.TotalHours;
            var players = sapi.World.AllOnlinePlayers.Where(p => p.Entity != null).ToArray();
            bool changed = false;

            foreach (var rift in placed.Values)
            {
                rift.DieAtTotalHours = Math.Max(rift.DieAtTotalHours, now + KeepAliveHours);
                bool someoneNear = players.Any(p => p.Entity.Pos.HorDistanceTo(rift.Position) < rifts.despawnDistance - 10);
                if (!someoneNear) continue;
                if (!rifts.riftsById.TryGetValue(rift.RiftId, out var live) || live != rift)
                {
                    if (rifts.riftsById.ContainsKey(rift.RiftId) && live != rift)
                    {
                        // id taken by some other rift: move ours to a fresh id
                        rift.RiftId = rifts.NextRiftId;
                    }
                    rifts.riftsById[rift.RiftId] = rift;
                    changed = true;
                }
            }
            if (changed)
            {
                // re-key in case ids moved
                placed = placed.Values.ToDictionary(r => r.RiftId);
                rifts.BroadCastRifts();
            }
        }
    }
}
