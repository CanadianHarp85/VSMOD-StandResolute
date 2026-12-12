using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.MathTools;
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
        const string SaveKey = "standresolute-placedrifts-v2"; // plain binary, no protobuf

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
                    if (bytes != null) placed = Decode(bytes);
                }
                catch (Exception e)
                {
                    api.Logger.Warning("[standresolute] Could not load placed rifts: {0}", e.Message);
                }
            };
            api.Event.GameWorldSave += () => api.WorldManager.SaveGame.StoreData(SaveKey, Encode(placed));
            api.Event.RegisterGameTickListener(Maintain, 2000, 1000);
        }

        static byte[] Encode(Dictionary<int, Rift> rifts)
        {
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms))
            {
                w.Write(1);
                w.Write(rifts.Count);
                foreach (var r in rifts.Values)
                {
                    w.Write(r.RiftId); w.Write(r.Size);
                    w.Write(r.Position.X); w.Write(r.Position.Y); w.Write(r.Position.Z);
                    w.Write(r.SpawnedTotalHours); w.Write(r.DieAtTotalHours);
                }
            }
            return ms.ToArray();
        }

        static Dictionary<int, Rift> Decode(byte[] bytes)
        {
            var res = new Dictionary<int, Rift>();
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(bytes));
            if (r.ReadInt32() != 1) throw new System.IO.InvalidDataException("Unsupported placed-rift save format.");
            int n = r.ReadInt32();
            const int BytesPerRift = sizeof(int) + sizeof(float) + 5 * sizeof(double);
            if (n < 0 || n > (r.BaseStream.Length - r.BaseStream.Position) / BytesPerRift)
                throw new System.IO.InvalidDataException("Invalid placed-rift count.");
            for (int i = 0; i < n; i++)
            {
                var rift = new Rift { RiftId = r.ReadInt32(), Size = r.ReadSingle(), Visible = true };
                rift.Position = new Vintagestory.API.MathTools.Vec3d(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
                rift.SpawnedTotalHours = r.ReadDouble(); rift.DieAtTotalHours = r.ReadDouble();
                if (!float.IsFinite(rift.Size) || rift.Size <= 0 ||
                    !double.IsFinite(rift.Position.X) || !double.IsFinite(rift.Position.Y) ||
                    !double.IsFinite(rift.Position.Z) || !double.IsFinite(rift.SpawnedTotalHours) ||
                    !double.IsFinite(rift.DieAtTotalHours)) continue;
                res[rift.RiftId] = rift;
            }
            return res;
        }

        public void Remember(Rift rift) => placed[rift.RiftId] = rift;
        public void Forget(int riftId) => placed.Remove(riftId);

        internal int AllocateRiftId()
        {
            int id;
            do id = rifts.NextRiftId;
            while (rifts.riftsById.ContainsKey(id) || placed.ContainsKey(id));
            return id;
        }

        void Maintain(float dt)
        {
            if (rifts == null || placed.Count == 0) return;
            double now = sapi.World.Calendar.TotalHours;
            var players = sapi.World.AllOnlinePlayers.Where(p => p.Entity != null).ToArray();
            bool changed = false;

            foreach (var rift in placed.Values.ToArray())
            {
                rift.DieAtTotalHours = Math.Max(rift.DieAtTotalHours, now + KeepAliveHours);
                int dimension = new BlockPos(0).SetAndCorrectDimension(rift.Position).dimension;
                bool someoneNear = players.Any(p => p.Entity.Pos.Dimension == dimension &&
                    p.Entity.Pos.HorDistanceTo(rift.Position) < rifts.despawnDistance - 10);
                if (!someoneNear) continue;
                changed |= Restore(rift);
            }
            if (changed) rifts.BroadCastRifts();
        }

        private bool Restore(Rift rift)
        {
            if (rifts.riftsById.TryGetValue(rift.RiftId, out var live))
            {
                if (live == rift) return false;
                if (live.Position?.Equals(rift.Position) == true && live.SpawnedTotalHours == rift.SpawnedTotalHours)
                {
                    // Both save records refer to the same rift. Keep the live instance.
                    live.DieAtTotalHours = Math.Max(live.DieAtTotalHours, rift.DieAtTotalHours);
                    live.Size = rift.Size;
                    live.Visible = true;
                    Remember(live);
                    return true;
                }
                int fresh = AllocateRiftId();
                Forget(rift.RiftId);
                rift.RiftId = fresh;
                Remember(rift);
            }
            rifts.riftsById[rift.RiftId] = rift;
            return true;
        }
    }
}
