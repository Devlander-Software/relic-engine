using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// An actor or creature that can fall into pits when not hopping or airborne.
    /// </summary>
    public interface IPitWalker : IActor
    {
        /// <summary>
        /// Whether it falls in right now: false while hopping, airborne or otherwise safe.
        /// </summary>
        bool CanFallIntoPit { get; }
        /// <summary>
        /// Where it comes back after a fall, by default.
        /// </summary>
        Vector3 RespawnPosition { get; }
        /// <summary>
        /// Plays the fall and puts it back at respawnPosition (damage and effects are up to the game).
        /// </summary>
        void FallIntoPit(Vector3 respawnPosition);
    }

    /// <summary>
    /// Evaluates pit hazards and respawn triggers for actors on the room grid.
    /// </summary>
    public static class PitLogic
    {
        /// <summary>
        /// Checks whether a walker falls into a pit at its current position. Returns whether a fall occurred.
        /// </summary>
        public static bool CheckFall(IPitWalker walker, bool isOverPit)
        {
            if (isOverPit && walker != null && walker.CanFallIntoPit)
            {
                walker.FallIntoPit(walker.RespawnPosition);
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Base trigger or volume component for a pit hole hazard.
    /// </summary>
    public class PitZoneBase : MonoBehaviour
    {
        /// <summary>
        /// Where a walker comes back, relative to the pit, when no respawn point is given.
        /// </summary>
        public virtual Vector3 RespawnOffset => Vector3.zero;

        /// <summary>
        /// Triggers a pit fall on the walker if eligible. Pass null for fallbackRespawn to use transform.position +
        /// RespawnOffset.
        /// </summary>
        public virtual bool TryTriggerFall(IPitWalker walker, Vector3? fallbackRespawn = null)
        {
            if (walker != null && walker.CanFallIntoPit)
            {
                Vector3 target = fallbackRespawn ?? (transform.position + RespawnOffset);
                walker.FallIntoPit(target);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Legacy overload that treats Vector3.zero as "no respawn point". Use TryTriggerFall(IPitWalker, Vector3?)
        /// instead.
        /// </summary>
        [Obsolete("Use TryTriggerFall(IPitWalker, Vector3?) instead; Vector3.zero is a valid respawn coordinate.")]
        public virtual bool TryTriggerFall(IPitWalker walker, Vector3 fallbackRespawn)
        {
            Vector3? respawn = fallbackRespawn != default ? fallbackRespawn : (Vector3?)null;
            return TryTriggerFall(walker, respawn);
        }
    }

    /// <summary>
    /// An actor or creature that can enter water, swim, or dive.
    /// </summary>
    public interface ISwimmer : IActor
    {
        /// <summary>
        /// Whether it can swim now (has the gear for deep water).
        /// </summary>
        bool CanSwim { get; }
        /// <summary>
        /// Whether it can dive under the surface now.
        /// </summary>
        bool CanDive { get; }
        /// <summary>
        /// Whether it is swimming. The game sets it, for example from WaterLogic.EvaluateSwimming.
        /// </summary>
        bool IsSwimming { get; set; }
        /// <summary>
        /// Whether it is under the surface.
        /// </summary>
        bool IsDiving { get; set; }
    }

    /// <summary>
    /// Logic for evaluating swimming conditions based on gear and actor motion state.
    /// </summary>
    public static class WaterLogic
    {
        /// <summary>
        /// Whether an actor swims: on a water tile, able to swim, and neither airborne nor being pulled.
        /// </summary>
        public static bool EvaluateSwimming(bool canSwim, bool isAirborne, bool isPulling, bool isWaterTile)
        {
            return canSwim && !isAirborne && !isPulling && isWaterTile;
        }
    }

    /// <summary>
    /// Base zone for deep water, currents, or fluid hazard areas.
    /// </summary>
    public abstract class WaterZoneBase : MonoBehaviour
    {
        /// <summary>
        /// Whether the water is too deep to wade: it needs swimming.
        /// </summary>
        public virtual bool DeepWater => true;
        /// <summary>
        /// Whether an actor can dive here.
        /// </summary>
        public virtual bool AllowsDiving => true;

        /// <summary>
        /// Evaluates whether an actor is allowed to enter or navigate this water.
        /// </summary>
        public abstract bool CanEnter(IActor actor);

        /// <summary>
        /// Called when an actor enters the water. Does nothing by default.
        /// </summary>
        public virtual void OnEnterWater(IActor actor) { }
        /// <summary>
        /// Called when an actor leaves the water. Does nothing by default.
        /// </summary>
        public virtual void OnExitWater(IActor actor) { }
    }

    /// <summary>
    /// Something in the world that can be turned up or excavated with a digging tool.
    /// </summary>
    public interface IDigTarget
    {
        /// <summary>
        /// Whether the spot has been dug.
        /// </summary>
        bool Dug { get; }
        /// <summary>
        /// Digs the spot if the actor can. True when it was dug now.
        /// </summary>
        bool TryDig(IActor actor);
    }

    /// <summary>
    /// A persistent ground tile or spot that can be excavated once, revealing hidden items.
    /// </summary>
    public abstract class DigSpotBase : MonoBehaviour, IDigTarget, IPersistentRestorable
    {
        /// <summary>
        /// Whether the spot has been dug, now or in a loaded save.
        /// </summary>
        public bool Dug { get; protected set; }
        /// <summary>
        /// The condition the actor must meet to dig here (a verb or item condition). "dig" by default.
        /// </summary>
        public virtual string RequiredCondition => "dig";

        /// <summary>
        /// Whether this actor can dig the spot now, for example by checking RequiredCondition against its inventory.
        /// </summary>
        public abstract bool CanDig(IActor actor);

        /// <summary>
        /// Digs once: marks the spot done (Persistent) and calls OnDug. False when already dug, done in the save, or
        /// CanDig says no.
        /// </summary>
        public virtual bool TryDig(IActor actor)
        {
            if (Dug) return false;
            if (Persistent.IsDone(gameObject))
            {
                Dug = true;
                return false;
            }

            if (!CanDig(actor)) return false;

            Dug = true;
            Persistent.MarkDone(gameObject);
            OnDug(actor);
            return true;
        }

        /// <summary>
        /// After a load: the spot shows as dug (OnRestoreDug), without giving its reward again.
        /// </summary>
        public virtual bool RestoreDone()
        {
            Dug = true;
            OnRestoreDug();
            return true;
        }

        protected virtual void OnDug(IActor actor)
        {
            OnRestoreDug();
        }

        protected virtual void OnRestoreDug() { }
    }

    /// <summary>
    /// Base class for solid world obstacles removed by a tool/interaction, saving their cleared state in Persistent.
    /// </summary>
    public abstract class ToolObstacleBase : MonoBehaviour, IPrompt
    {
        /// <summary>
        /// The HUD hint shown near the obstacle.
        /// </summary>
        public abstract string Prompt { get; }

        /// <summary>
        /// Clears the obstacle for good: marks it done (Persistent), calls OnRemoved, and destroys it.
        /// </summary>
        public virtual void Remove()
        {
            Persistent.MarkDone(gameObject);
            OnRemoved();
            Destroy(gameObject);
        }

        protected virtual void OnRemoved() { }
    }
}
