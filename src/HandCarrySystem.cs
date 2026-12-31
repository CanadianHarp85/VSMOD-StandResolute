using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace StandResolute
{
    /// <summary>
    /// The giant hand that comes down with lightning, closes around a player and carries them up and away.
    /// Another mod (RetroTale, for its Resolute discs) calls <see cref="HoldForHand"/> every tick while it wants
    /// a player taken, and moves the player somewhere else once that returns false.
    ///
    /// A player's own client decides where they stand, so the server only times the carry and marks the player with a
    /// synced attribute. The player physics are patched to hand the position over to the carry, which also lets the
    /// hand lift people through ceilings.
    /// </summary>
    public class HandCarrySystem : ModSystem
    {
        public const string CarryAttr = "standresolute-handcarry";

        // Seconds since the hand appeared.
        public const float GrabAt = 2.4f, LiftAt = 3.2f, Duration = 6.6f;
        public const double LiftHeight = 24;
        /// <summary>If whoever asked for the carry can't move the player away in this long, the hand lets go.</summary>
        const float GiveUpAfter = 30f;
        const float ForgetAfter = 3f, SafeAfter = 6f;

        class Carry
        {
            public IServerPlayer Player;
            public long Started, LastAsked;
            public int Dimension;
            public bool Released;
            public Vec3d PutBack;   // only for the test command
        }

        static Harmony harmony;
        static int patchUsers;

        ICoreServerAPI sapi;
        readonly Dictionary<string, Carry> carries = new Dictionary<string, Carry>();
        readonly Dictionary<long, long> safeUntil = new Dictionary<long, long>();
        int lastId;

        static HandCarryRenderer renderer;

        public override double ExecuteOrder() => 0.31;

        public override void Start(ICoreAPI api)
        {
            // Client and server of a singleplayer game share the process, so patch once.
            lock (typeof(HandCarrySystem))
            {
                if (patchUsers++ > 0) return;
                harmony = new Harmony("standresolute.handcarry");
                harmony.Patch(AccessTools.Method(typeof(EntityBehaviorPlayerPhysics), nameof(EntityBehaviorPlayerPhysics.SimPhysics)),
                    prefix: new HarmonyMethod(typeof(HandCarrySystem), nameof(BeforeOwnPhysics)));
                harmony.Patch(AccessTools.Method(typeof(EntityBehaviorPlayerPhysics), nameof(EntityBehaviorPlayerPhysics.HandleRemotePhysics)),
                    prefix: new HarmonyMethod(typeof(HandCarrySystem), nameof(BeforeRemotePhysics)));
            }
        }

        // ================================================================ physics

        public static bool IsCarried(Entity e) => e != null && e.WatchedAttributes.GetInt(CarryAttr, 0) != 0;

        /// <summary>How far above the ground a held player is, a given time after the hand appeared.</summary>
        public static double LiftAtTime(double seconds)
        {
            double u = GameMath.Clamp((seconds - LiftAt) / (Duration - LiftAt), 0, 1);
            return LiftHeight * u * u;
        }

        // Runs on a player's own client, 60 times a second.
        static bool BeforeOwnPhysics(EntityBehaviorPlayerPhysics __instance, float dt, EntityPos pos, Vec3d ___prevPos)
        {
            var entity = __instance.entity;
            if (entity.World.Side != EnumAppSide.Client || !IsCarried(entity)) return true;
            var held = renderer?.HoldOwnPlayer(entity, dt);
            if (held == null) return true;
            ___prevPos.Set(pos);
            pos.SetPos(held);
            pos.Motion.Set(0, 0, 0);
            entity.OnGround = false;
            entity.Swimming = false;
            return false;
        }

        // Runs on the server for everyone, and on clients for other players. Without this the server would stop the
        // player at the first ceiling and count the way up as a fall.
        static bool BeforeRemotePhysics(EntityBehaviorPlayerPhysics __instance)
        {
            var entity = __instance.entity;
            if (!IsCarried(entity)) return true;
            entity.Pos.Motion.Set(0, 0, 0);
            entity.PositionBeforeFalling.Set(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
            entity.OnGround = false;
            return false;
        }

        // ================================================================ server

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Event.RegisterGameTickListener(OnServerTick, 100);
            api.Event.PlayerNowPlaying += plr =>
            {
                // A save made in the middle of a carry must not leave the player frozen.
                plr.Entity.WatchedAttributes.RemoveAttribute(CarryAttr);
                var health = plr.Entity.GetBehavior<EntityBehaviorHealth>();
                if (health != null) health.onDamaged += (damage, source) => IsSafe(plr.Entity) && source.Type != EnumDamageType.Heal ? 0 : damage;
            };
            api.Event.PlayerDisconnect += plr => carries.Remove(plr.PlayerUID);
            api.ChatCommands.Create("gianthand")
                .WithDescription("Shows the giant hand: it picks you up, then puts you back where you stood.")
                .RequiresPrivilege(Privilege.controlserver)
                .RequiresPlayer()
                .HandleWith(args =>
                {
                    var plr = (IServerPlayer)args.Caller.Player;
                    if (carries.ContainsKey(plr.PlayerUID)) return TextCommandResult.Error("The hand is already here.");
                    var at = plr.Entity.Pos;
                    var back = new Vec3d(at.X, at.InternalY, at.Z);
                    if (!HoldForHand(plr)) return TextCommandResult.Error("GiantHandCarriesPlayers is off in standresolute.json.");
                    carries[plr.PlayerUID].PutBack = back;
                    return TextCommandResult.Success("The Great Hand is coming for you.");
                });
        }

        bool IsSafe(Entity e) => IsCarried(e) || safeUntil.TryGetValue(e.EntityId, out long until) && sapi.World.ElapsedMilliseconds < until;

        /// <summary>
        /// Call every tick for a player who is being thrown out of a place. The first call sends the hand. Returns true
        /// while the hand is still at work, and false once it's time to move the player (or if there is no hand).
        /// Keep calling until the player has left: the hand holds on until they are in another dimension.
        /// </summary>
        public bool HoldForHand(IServerPlayer plr)
        {
            var entity = plr?.Entity;
            if (sapi == null || entity == null || !entity.Alive || !StandResoluteMod.Config.GiantHandCarriesPlayers) return false;
            long now = sapi.World.ElapsedMilliseconds;
            if (!carries.TryGetValue(plr.PlayerUID, out var carry))
            {
                if (entity.MountedOn != null) entity.TryUnmount();
                carries[plr.PlayerUID] = carry = new Carry { Player = plr, Started = now, Dimension = entity.Pos.Dimension };
                if (++lastId == 0) lastId = 1;
                entity.WatchedAttributes.SetInt(CarryAttr, lastId);
                Mod.Logger.Notification("The giant hand is taking {0}.", plr.PlayerName);
            }
            carry.LastAsked = now;
            return !carry.Released && now - carry.Started < Duration * 1000;
        }

        void OnServerTick(float dt)
        {
            if (carries.Count == 0) return;
            long now = sapi.World.ElapsedMilliseconds;
            foreach (var (uid, carry) in carries.ToArray())
            {
                var plr = carry.Player;
                var entity = plr.Entity;
                if (entity == null) { carries.Remove(uid); continue; }

                if (carry.PutBack != null)
                {
                    carry.LastAsked = now;
                    if (now - carry.Started >= Duration * 1000)
                    {
                        Release(entity, carry, now);
                        carries.Remove(uid);
                        entity.TeleportToDouble(carry.PutBack.X, carry.PutBack.Y, carry.PutBack.Z);
                        continue;
                    }
                }

                bool left = entity.Pos.Dimension != carry.Dimension;
                bool forgotten = now - carry.LastAsked > ForgetAfter * 1000;
                if (left || forgotten || !entity.Alive)
                {
                    Release(entity, carry, now);
                    carries.Remove(uid);
                }
                else if (!carry.Released && now - carry.Started > (Duration + GiveUpAfter) * 1000)
                {
                    Mod.Logger.Warning("The giant hand had nowhere to take {0} and let go.", plr.PlayerName);
                    Release(entity, carry, now);
                }
            }
        }

        void Release(Entity entity, Carry carry, long now)
        {
            if (carry.Released) return;
            carry.Released = true;
            entity.WatchedAttributes.RemoveAttribute(CarryAttr);
            safeUntil[entity.EntityId] = now + (long)(SafeAfter * 1000);
        }

        // ================================================================ client

        public override void StartClientSide(ICoreClientAPI api) => renderer = new HandCarryRenderer(api);

        public override void Dispose()
        {
            if (sapi == null)
            {
                renderer?.Dispose();
                renderer = null;
            }
            lock (typeof(HandCarrySystem))
            {
                if (patchUsers > 0 && --patchUsers == 0)
                {
                    harmony?.UnpatchAll(harmony.Id);
                    harmony = null;
                }
            }
        }
    }
}
