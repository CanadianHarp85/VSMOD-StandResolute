using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace StandResolute
{
    public class StandResoluteMod : ModSystem
    {
        public const string ModId = "standresolute";
        public const string ConfigFile = "standresolute.json";
        public const string ResoluteKillAttr = "standresolute-resolutekill";

        public static ResoluteConfig Config { get; private set; } = new ResoluteConfig();

        ICoreAPI api;
        ICoreServerAPI sapi;
        ResoluteStormSystem storms;
        readonly HashSet<long> trimmedDrifters = new HashSet<long>();

        public override double ExecuteOrder() => 0.05;

        public override void Start(ICoreAPI api)
        {
            this.api = api;
            api.RegisterEntity("EntityValkoyev", typeof(EntityValkoyev));
            api.RegisterEntityBehaviorClass("standresolute.valkoyevwings", typeof(EntityBehaviorValkoyevWings));
            api.RegisterItemClass("ItemRiftBottle", typeof(ItemRiftBottle));
            // AI tasks only run on the server. Registering from the client too would write the
            // shared static registry while the singleplayer server thread reads it.
            if (api.Side == EnumAppSide.Server) AiTaskRegistry.Register<AiTaskSonicBlast>("standresolute.sonicblast");

            // In singleplayer the server already loaded the (static, shared) config.
            if (api is Vintagestory.API.Client.ICoreClientAPI capi && capi.IsSinglePlayer) return;

            try
            {
                Config = api.LoadModConfig<ResoluteConfig>(ConfigFile) ?? new ResoluteConfig();
                if (api.Side == EnumAppSide.Server) api.StoreModConfig(Config, ConfigFile);
            }
            catch (Exception e)
            {
                api.Logger.Warning("[standresolute] Could not read config, using defaults: {0}", e.Message);
                Config = new ResoluteConfig();
            }
        }

        public override void AssetsFinalize(ICoreAPI api)
        {
            if (api.Side != EnumAppSide.Server) return;
            int patched = 0;
            foreach (EntityProperties type in api.World.EntityTypes)
            {
                if (type?.Code == null || type.Code.Domain != "game") continue;
                string p = type.Code.Path;
                if (!p.StartsWith("bear-") && !p.StartsWith("wolf-")) continue;
                if (AddFleeTask(type.Server)) patched++;
            }
            api.Logger.Notification("[standresolute] {0} bear and wolf types now fear the Valkoyev.", patched);
        }

        static bool AddFleeTask(EntitySidedProperties side)
        {
            var behs = side?.BehaviorsAsJsonObj;
            if (behs == null) return false;
            for (int i = 0; i < behs.Length; i++)
            {
                if (behs[i]["code"].AsString() != "taskai") continue;
                JObject tok = behs[i].Token.DeepClone() as JObject;
                if (!(tok?["aitasks"] is JArray tasks)) return false;
                tasks.Insert(0, JObject.Parse(@"{
                    code: 'fleeentity',
                    entityCodes: ['valkoyev'],
                    priority: 9,
                    priorityForCancel: 10,
                    movespeed: 0.045,
                    seekingRange: 18,
                    fleeingDistance: 40,
                    fleeDurationMs: 12000,
                    executionChance: 0.6,
                    retaliateAttacks: false,
                    animation: 'Run',
                    animationSpeed: 2
                }"));
                behs[i] = new JsonObject(tok);
                return true;
            }
            return false;
        }

        GiantHandRenderer giantHand;

        public override void StartClientSide(Vintagestory.API.Client.ICoreClientAPI capi)
        {
            GoldenGearHud.Start(capi);
            giantHand = new GiantHandRenderer(capi);
            new DaveStare(capi);
        }

        public override void Dispose()
        {
            if (api?.Side == EnumAppSide.Client)
            {
                GoldenGearHud.Stop();
                giantHand?.Dispose();
                giantHand = null;
            }
            base.Dispose();
        }

        public override void StartServerSide(ICoreServerAPI sapi)
        {
            this.sapi = sapi;
            storms = sapi.ModLoader.GetModSystem<ResoluteStormSystem>();
            sapi.Event.OnEntityDeath += OnEntityDeath;
            sapi.Event.OnEntitySpawn += WatchDrifter;
            sapi.Event.OnEntityLoaded += WatchDrifter;
        }

        static bool IsDrifter(Entity e) => e?.Code != null && e.Code.Path.StartsWith("drifter-");

        void OnEntityDeath(Entity entity, DamageSource source)
        {
            if (!IsDrifter(entity)) return;
            if (storms != null && storms.StormActive)
            {
                entity.WatchedAttributes.SetBool(ResoluteKillAttr, true);
            }
        }

        void WatchDrifter(Entity entity)
        {
            if (!IsDrifter(entity)) return;
            entity.WatchedAttributes.RegisterModifiedListener("harvestableInv", () => TrimGears(entity));
        }

        // Drifters killed during a Resolute Storm keep only a fraction of their temporal gears.
        void TrimGears(Entity entity)
        {
            if (!entity.WatchedAttributes.GetBool(ResoluteKillAttr)) return;
            if (entity.WatchedAttributes.GetBool("standresolute-gearstrimmed")) return;
            if (!trimmedDrifters.Add(entity.EntityId)) return;
            var hv = entity.GetBehavior<EntityBehaviorHarvestable>();
            if (hv?.Inventory == null) return;

            sapi.Event.EnqueueMainThreadTask(() =>
            {
                try
                {
                    bool changed = false;
                    foreach (ItemSlot slot in hv.Inventory)
                    {
                        var stack = slot.Itemstack;
                        if (stack?.Collectible?.Code == null) continue;
                        if (stack.Collectible.Code.Domain != "game" || stack.Collectible.Code.Path != "gear-temporal") continue;
                        int keep = 0;
                        for (int i = 0; i < stack.StackSize; i++)
                        {
                            if (sapi.World.Rand.NextDouble() < Config.DrifterGearKeepChance) keep++;
                        }
                        if (keep == stack.StackSize) continue;
                        if (keep == 0) slot.Itemstack = null; else stack.StackSize = keep;
                        slot.MarkDirty();
                        changed = true;
                    }
                    entity.WatchedAttributes.SetBool("standresolute-gearstrimmed", true);
                    if (changed)
                    {
                        var tree = new TreeAttribute();
                        hv.Inventory.ToTreeAttributes(tree);
                        entity.WatchedAttributes["harvestableInv"] = tree;
                        entity.WatchedAttributes.MarkPathDirty("harvestableInv");
                    }
                }
                finally
                {
                    trimmedDrifters.Remove(entity.EntityId);
                }
            }, "standresolute-trimgears");
        }
    }
}
