using System;
using System.Linq;
using System.IO;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// Storm state. Saved with a plain BinaryWriter (no protobuf) and synced to clients through a
    /// player WatchedAttribute (no network channel): protobuf type-model building on the client and
    /// server threads at once in singleplayer could crash the game while it was loading.
    /// </summary>
    public class ResoluteStormData
    {
        public bool Active;
        public double StartTotalDays;
        public double EndTotalDays;
        public double NextStormTotalDays = -1;
        public bool WarningSent;
        public int StormId;
        public int ScheduleVersion;

        public byte[] ToBytes()
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms))
            {
                w.Write(1); // format
                w.Write(Active); w.Write(StartTotalDays); w.Write(EndTotalDays); w.Write(NextStormTotalDays);
                w.Write(WarningSent); w.Write(StormId); w.Write(ScheduleVersion);
            }
            return ms.ToArray();
        }

        public static ResoluteStormData FromBytes(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            r.ReadInt32();
            return new ResoluteStormData
            {
                Active = r.ReadBoolean(), StartTotalDays = r.ReadDouble(), EndTotalDays = r.ReadDouble(),
                NextStormTotalDays = r.ReadDouble(), WarningSent = r.ReadBoolean(), StormId = r.ReadInt32(),
                ScheduleVersion = r.ReadInt32()
            };
        }
    }

    public class ResoluteStormSystem : ModSystem
    {
        public const string StormIdAttr = "standresolute-stormid";
        static readonly AssetLocation ValkoyevCode = new AssetLocation("standresolute", "valkoyev");

        ICoreAPI api;
        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        public const string ClientStormAttr = "standresolute-stormactive";
        const string SaveKey = "standresolute-stormdata-v3";
        ResoluteStormData data = new ResoluteStormData();
        float spawnAccum;

        // client
        AmbientModifier ambient;
        float clientStrength;
        long clientParticleListener;

        public bool StormActive => data.Active;
        public ResoluteStormData Data => data;

        public override double ExecuteOrder() => 0.2;

        public override void Start(ICoreAPI api)
        {
            this.api = api;
        }

        // ---------------------------------------------------------------- server

        public override void StartServerSide(ICoreServerAPI sapi)
        {
            this.sapi = sapi;

            sapi.Event.SaveGameLoaded += () =>
            {
                try
                {
                    byte[] bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                    if (bytes != null) data = ResoluteStormData.FromBytes(bytes);
                }
                catch (Exception e)
                {
                    sapi.Logger.Warning("[standresolute] Could not load storm data: {0}", e.Message);
                    data = new ResoluteStormData();
                }
                data ??= new ResoluteStormData();
                if (data.ScheduleVersion < 2)
                {
                    data.ScheduleVersion = 2;
                    if (!data.Active) data.NextStormTotalDays = -1;
                }
            };
            sapi.Event.GameWorldSave += () => sapi.WorldManager.SaveGame.StoreData(SaveKey, data.ToBytes());
            sapi.Event.PlayerNowPlaying += plr => SyncPlayer(plr);
            sapi.Event.OnEntityLoaded += OnEntityLoaded;
            sapi.Event.RegisterGameTickListener(OnServerTick, 1000);

            HookRifts();
            RegisterCommands();
        }

        void HookRifts()
        {
            var rifts = sapi.ModLoader.GetModSystem<ModSystemRifts>();
            if (rifts == null)
            {
                sapi.Logger.Warning("[standresolute] Rift system not found; Resolute Storms will not block rifts.");
                return;
            }
            rifts.OnTrySpawnRift += (BlockPos pos, ref EnumHandling handling) =>
            {
                if (data.Active) handling = EnumHandling.PreventDefault;
            };
        }

        void RegisterCommands()
        {
            var parsers = sapi.ChatCommands.Parsers;
            sapi.ChatCommands.Create("resolutestorm")
                .WithDescription("Control Resolute Storms (Stand Resolute mod)")
                .RequiresPrivilege(Privilege.controlserver)
                .BeginSubCommand("start")
                    .WithDescription("Start a Resolute Storm now. Optional duration in days.")
                    .WithArgs(parsers.OptionalDouble("days", -1))
                    .HandleWith(args =>
                    {
                        double d = (double)args[0];
                        StartStorm(d > 0 ? d : RandomDurationDays());
                        return TextCommandResult.Success("Resolute Storm started.");
                    })
                .EndSubCommand()
                .BeginSubCommand("stop")
                    .WithDescription("End the current Resolute Storm.")
                    .HandleWith(args =>
                    {
                        if (!data.Active) return TextCommandResult.Success("No Resolute Storm is active.");
                        EndStorm();
                        return TextCommandResult.Success("Resolute Storm ended.");
                    })
                .EndSubCommand()
                .BeginSubCommand("next")
                    .WithDescription("Show when the next Resolute Storm comes.")
                    .HandleWith(args =>
                    {
                        double now = sapi.World.Calendar.TotalDays;
                        if (data.Active) return TextCommandResult.Success(string.Format("A Resolute Storm is active for another {0:0.##} days.", data.EndTotalDays - now));
                        if (!StandResoluteMod.Config.StormsEnabled) return TextCommandResult.Success("Resolute Storms are disabled in the config.");
                        return TextCommandResult.Success(string.Format("Next Resolute Storm in {0:0.##} days.", data.NextStormTotalDays - now));
                    })
                .EndSubCommand();
        }

        void ScheduleNext()
        {
            var cfg = StandResoluteMod.Config;
            float min = Math.Max(0.5f, cfg.StormIntervalDaysMin);
            float max = Math.Max(min, cfg.StormIntervalDaysMax);
            data.NextStormTotalDays = sapi.World.Calendar.TotalDays + min + sapi.World.Rand.NextDouble() * (max - min);
            data.WarningSent = false;
        }

        double RandomDurationDays()
        {
            var cfg = StandResoluteMod.Config;
            float min = Math.Max(0.1f, cfg.StormHoursMin);
            float max = Math.Max(min, cfg.StormHoursMax);
            double hours = min + sapi.World.Rand.NextDouble() * (max - min);
            return hours / Math.Max(1f, sapi.World.Calendar.HoursPerDay);
        }

        bool TemporalStormActive()
        {
            var tss = sapi.ModLoader.GetModSystem<SystemTemporalStability>();
            return tss?.StormData?.nowStormActive == true;
        }

        void OnServerTick(float dt)
        {
            var cfg = StandResoluteMod.Config;
            double now = sapi.World.Calendar.TotalDays;

            if (data.Active)
            {
                if (now >= data.EndTotalDays)
                {
                    EndStorm();
                    return;
                }
                spawnAccum += dt;
                if (spawnAccum >= Math.Max(1f, cfg.SpawnIntervalSeconds))
                {
                    spawnAccum = 0;
                    foreach (IServerPlayer plr in sapi.World.AllOnlinePlayers)
                    {
                        if (plr.ConnectionState == EnumClientState.Playing && plr.Entity != null) TrySpawnFor(plr);
                    }
                }
                return;
            }

            if (!cfg.StormsEnabled) return;
            if (data.NextStormTotalDays < 0) { ScheduleNext(); return; }

            double left = data.NextStormTotalDays - now;
            if (!data.WarningSent && left < cfg.WarningDaysBefore && left > 0)
            {
                data.WarningSent = true;
                Broadcast(Lang.Get("standresolute:storm-approaching"));
            }
            if (left <= 0)
            {
                if (TemporalStormActive())
                {
                    data.NextStormTotalDays = now + 0.5; // never overlap a temporal storm
                    return;
                }
                StartStorm(RandomDurationDays());
            }
        }

        public void StartStorm(double durationDays)
        {
            double now = sapi.World.Calendar.TotalDays;
            data.Active = true;
            data.StartTotalDays = now;
            data.EndTotalDays = now + Math.Max(0.01, durationDays);
            data.StormId++;
            spawnAccum = StandResoluteMod.Config.SpawnIntervalSeconds; // first wave right away
            Broadcast(Lang.Get("standresolute:storm-begins"));
            foreach (IServerPlayer plr in sapi.World.AllOnlinePlayers)
            {
                if (plr.Entity == null) continue;
                sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/deepbell"), plr.Entity, null, false, 64, 0.8f);
            }
            SyncAll();
        }

        public void EndStorm()
        {
            data.Active = false;
            Broadcast(Lang.Get("standresolute:storm-ends"));
            ScheduleNext();
            SyncAll();
            sapi.ModLoader.GetModSystem<ResoluteRiftSystem>()?.CloseStormRifts();

            foreach (Entity e in sapi.World.LoadedEntities.Values.ToArray())
            {
                if (e is EntityValkoyev v && v.Alive && v.WatchedAttributes.GetInt(StormIdAttr, 0) > 0)
                {
                    v.Ascend();
                }
            }
        }

        void OnEntityLoaded(Entity e)
        {
            // A storm Valkoyev from a storm that has ended (e.g. its chunk was unloaded) quietly leaves.
            if (!(e is EntityValkoyev) && !(e is EntityResoluteRift)) return;
            int id = e.WatchedAttributes.GetInt(StormIdAttr, 0);
            if (id <= 0) return;
            if (!data.Active || id != data.StormId)
            {
                sapi.Event.EnqueueMainThreadTask(() => { if (e.Alive) e.Die(EnumDespawnReason.Expire); }, "standresolute-despawn");
            }
        }

        void SyncPlayer(IPlayer plr)
        {
            var e = plr?.Entity;
            if (e == null) return;
            if (e.WatchedAttributes.GetBool(ClientStormAttr) != data.Active) e.WatchedAttributes.SetBool(ClientStormAttr, data.Active);
        }

        void SyncAll()
        {
            foreach (IPlayer plr in sapi.World.AllOnlinePlayers) SyncPlayer(plr);
        }

        void Broadcast(string msg)
        {
            sapi.BroadcastMessageToAllGroups(msg, EnumChatType.Notification);
        }

        void TrySpawnFor(IServerPlayer plr)
        {
            var cfg = StandResoluteMod.Config;
            var ppos = plr.Entity.Pos;
            int near = sapi.World.GetEntitiesAround(ppos.XYZ, 64, 64, e => e is EntityValkoyev && e.Alive).Length;
            if (near >= cfg.MaxValkoyevPerPlayer) return;

            EntityProperties type = sapi.World.GetEntityType(ValkoyevCode);
            if (type == null) return;

            var rand = sapi.World.Rand;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                double dist = cfg.SpawnMinDistance + rand.NextDouble() * Math.Max(1, cfg.SpawnMaxDistance - cfg.SpawnMinDistance);
                double ang = rand.NextDouble() * GameMath.TWOPI;
                int x = (int)(ppos.X + Math.Cos(ang) * dist);
                int z = (int)(ppos.Z + Math.Sin(ang) * dist);
                var bpos = new BlockPos(x, 0, z, ppos.Dimension);
                if (sapi.World.BlockAccessor.GetChunkAtBlockPos(bpos) == null) continue;
                int surface = sapi.World.BlockAccessor.GetRainMapHeightAt(bpos);
                if (surface <= 0) continue;
                bpos.Y = surface;
                Block ground = sapi.World.BlockAccessor.GetBlock(bpos, BlockLayersAccess.Fluid);
                if (ground.IsLiquid()) continue;

                double y = surface + 1 + cfg.SpawnDropHeight;
                Entity e = sapi.World.ClassRegistry.CreateEntity(type);
                e.Pos.SetPosWithDimension(new Vec3d(x + 0.5, y + ppos.Dimension * BlockPos.DimensionBoundary, z + 0.5));
                e.Pos.Yaw = (float)(rand.NextDouble() * GameMath.TWOPI);
                e.WatchedAttributes.SetInt(StormIdAttr, data.StormId);
                e.WatchedAttributes.SetInt(EntityValkoyev.FlightModeAttr, (int)EnumValkFlight.Hover);
                sapi.World.SpawnEntity(e);
                EntityValkoyev.SpawnArrivalParticles(sapi.World, e.Pos.XYZ);
                sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/translocate-breakdimension"), e.Pos.X, e.Pos.Y, e.Pos.Z, null, true, 48, 0.6f);
                return;
            }
        }

        // ---------------------------------------------------------------- client

        public override void StartClientSide(ICoreClientAPI capi)
        {
            this.capi = capi;
            capi.Event.RegisterGameTickListener(OnClientTick, 50);
            clientParticleListener = capi.Event.RegisterGameTickListener(OnClientParticles, 200);
        }

        void OnClientTick(float dt)
        {
            bool active = capi.World.Player?.Entity?.WatchedAttributes.GetBool(ClientStormAttr) == true;
            float target = active ? 1f : 0f;
            clientStrength += GameMath.Clamp(target - clientStrength, -dt * 0.15f, dt * 0.15f);

            if (ambient == null)
            {
                ambient = new AmbientModifier
                {
                    AmbientColor = new WeightedFloatArray(new float[] { 1.25f, 1.12f, 0.8f, 1f }, 0),
                    FogColor = new WeightedFloatArray(new float[] { 1f, 0.9f, 0.62f, 1f }, 0),
                    FogDensity = new WeightedFloat(0.0045f, 0),
                    SceneBrightness = new WeightedFloat(1.15f, 0),
                }.EnsurePopulated();
                capi.Ambient.CurrentModifiers["standresolute-storm"] = ambient;
            }
            float w = clientStrength * 0.6f;
            ambient.AmbientColor.Weight = w;
            ambient.FogColor.Weight = w;
            ambient.FogDensity.Weight = w * 0.6f;
            ambient.SceneBrightness.Weight = w * 0.5f;
        }

        // Soft golden motes drifting down around the player while the storm lasts.
        void OnClientParticles(float dt)
        {
            if (clientStrength < 0.05f) return;
            var plr = capi.World.Player?.Entity;
            if (plr == null) return;
            var p = plr.Pos.XYZ;
            var props = new SimpleParticleProperties(
                3 * clientStrength, 6 * clientStrength,
                ColorUtil.ToRgba(200, 255, 225, 120),
                p.AddCopy(-14, 4, -14), p.AddCopy(14, 12, 14),
                new Vec3f(-0.05f, -0.25f, -0.05f), new Vec3f(0.05f, -0.1f, 0.05f),
                6f, 0f, 0.15f, 0.35f, EnumParticleModel.Quad);
            props.VertexFlags = 200 & VertexFlags.GlowLevelBitMask;
            props.WindAffected = true;
            props.ShouldDieInLiquid = true;
            props.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150);
            capi.World.SpawnParticles(props);
        }
    }
}
