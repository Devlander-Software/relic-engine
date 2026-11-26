using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // An actor or creature that can fall into pits when not hopping or airborne.
    public interface IPitWalker : IActor
    {
        bool CanFallIntoPit { get; }
        Vector3 RespawnPosition { get; }
        void FallIntoPit(Vector3 respawnPosition);
    }

    // Evaluates pit hazards and respawn triggers for actors on the room grid.
    public static class PitLogic
    {
        // Checks whether a walker falls into a pit at its current position. Returns whether a fall occurred.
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

    // Base trigger or volume component for a pit hole hazard.
    public class PitZoneBase : MonoBehaviour
    {
        public virtual Vector3 RespawnOffset => Vector3.zero;

        // Triggers a pit fall on the walker if eligible. Pass null for fallbackRespawn to use transform.position + RespawnOffset.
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

        // Legacy overload that treats Vector3.zero as "no respawn point". Use TryTriggerFall(IPitWalker, Vector3?) instead.
        [Obsolete("Use TryTriggerFall(IPitWalker, Vector3?) instead; Vector3.zero is a valid respawn coordinate.")]
        public virtual bool TryTriggerFall(IPitWalker walker, Vector3 fallbackRespawn)
        {
            Vector3? respawn = fallbackRespawn != default ? fallbackRespawn : (Vector3?)null;
            return TryTriggerFall(walker, respawn);
        }
    }

    // An actor or creature that can enter water, swim, or dive.
    public interface ISwimmer : IActor
    {
        bool CanSwim { get; }
        bool CanDive { get; }
        bool IsSwimming { get; set; }
        bool IsDiving { get; set; }
    }

    // Logic for evaluating swimming conditions based on gear and actor motion state.
    public static class WaterLogic
    {
        public static bool EvaluateSwimming(bool canSwim, bool isAirborne, bool isPulling, bool isWaterTile)
        {
            return canSwim && !isAirborne && !isPulling && isWaterTile;
        }
    }

    // Base zone for deep water, currents, or fluid hazard areas.
    public abstract class WaterZoneBase : MonoBehaviour
    {
        public virtual bool DeepWater => true;
        public virtual bool AllowsDiving => true;

        // Evaluates whether an actor is allowed to enter or navigate this water.
        public abstract bool CanEnter(IActor actor);

        public virtual void OnEnterWater(IActor actor) { }
        public virtual void OnExitWater(IActor actor) { }
    }

    // Something in the world that can be turned up or excavated with a digging tool.
    public interface IDigTarget
    {
        bool Dug { get; }
        bool TryDig(IActor actor);
    }

    // A persistent ground tile or spot that can be excavated once, revealing hidden items.
    public abstract class DigSpotBase : MonoBehaviour, IDigTarget, IPersistentRestorable
    {
        public bool Dug { get; protected set; }
        public virtual string RequiredCondition => "dig";

        public abstract bool CanDig(IActor actor);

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

    // Base class for solid world obstacles removed by a tool/interaction, saving their cleared state in Persistent.
    public abstract class ToolObstacleBase : MonoBehaviour, IPrompt
    {
        public abstract string Prompt { get; }

        public virtual void Remove()
        {
            Persistent.MarkDone(gameObject);
            OnRemoved();
            Destroy(gameObject);
        }

        protected virtual void OnRemoved() { }
    }
}
