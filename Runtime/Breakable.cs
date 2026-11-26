using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // A kind of damage an actor or projectile deals to obstacles and enemies. The engine defines one, Throw, which
    // ThrownObstacleBase deals when a thrown object lands. A game defines its own, usually as static readonly fields:
    //     public static readonly DamageKind Sword = new DamageKind(0, "Sword");
    // Kinds are equal when their ids are; ids from 0 up are the game's, and Throw's is -1. default(DamageKind) has id 0,
    // so a game's first kind is what an unset value means.
    public readonly struct DamageKind : IEquatable<DamageKind>
    {
        public DamageKind(int id, string name)
        {
            Id = id;
            Name = name;
        }

        public int Id { get; }
        public string Name { get; }

        // A thrown object hitting something (ThrownObstacleBase).
        public static readonly DamageKind Throw = new DamageKind(-1, "Throw");

        public bool Equals(DamageKind other) => Id == other.Id;
        public override bool Equals(object obj) => obj is DamageKind other && Equals(other);
        public override int GetHashCode() => Id;
        public static bool operator ==(DamageKind a, DamageKind b) => a.Id == b.Id;
        public static bool operator !=(DamageKind a, DamageKind b) => a.Id != b.Id;
        public override string ToString() => string.IsNullOrEmpty(Name) ? $"damage {Id}" : Name;
    }

    // An obstacle or entity in the world that can be lifted, held above an actor's head, and thrown.
    public interface ILiftable
    {
        bool Liftable { get; }
        string LiftCondition { get; }
        void Lift(Transform holder);
    }

    // An obstacle that reacts to incoming damage and can be broken or shattered.
    public interface IBreakableObstacle
    {
        bool BreaksFrom(DamageKind damage);
        bool Hit(DamageKind damage);
        void Shatter();
    }

    // Receiver interface for anything that can be damaged by a thrown projectile or attack.
    public interface IDamageReceiver
    {
        void Hit(Vector3 fromPosition, int damage, DamageKind kind);
    }

    // Base class for solid tile obstacles that react to specific tools / damage types or can be lifted.
    public abstract class BreakableObstacleBase : MonoBehaviour, ILiftable, IBreakableObstacle
    {
        public virtual bool Liftable => false;
        public virtual string LiftCondition => "lift";
        public virtual Vector3 CarryOffset => new Vector3(0f, 1.55f, 0f);

        // Held above the player's head: its collider (3D or 2D) is disabled and it is parented to the holder.
        public virtual void Lift(Transform holder)
        {
            var col = GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
            }

            var col2D = GetComponent<Collider2D>();
            if (col2D != null)
            {
                col2D.enabled = false;
            }

            transform.SetParent(holder, false);
            transform.localPosition = CarryOffset;
            transform.localRotation = Quaternion.identity;
        }

        public abstract bool BreaksFrom(DamageKind damage);

        // Returns whether it broke from this damage.
        public virtual bool Hit(DamageKind damage)
        {
            if (!BreaksFrom(damage))
            {
                return false;
            }

            Shatter();
            return true;
        }

        // Breaks the obstacle, marks persistent state if applicable, and destroys the game object.
        public virtual void Shatter()
        {
            OnShatter();
            Persistent.MarkDone(gameObject);
            Destroy(gameObject);
        }

        // Game-specific visual/audio feedback and item drops.
        protected virtual void OnShatter() { }
    }

    // Base class for a lifted obstacle in flight. It flies straight until it hits a target,
    // obstacle, or exceeds its range, then shatters.
    public abstract class ThrownObstacleBase : MonoBehaviour
    {
        protected virtual float Speed => 11f;
        protected virtual float Range => 5f;
        protected virtual float Radius => 0.45f;
        protected virtual float Height => 0.8f;
        protected virtual float FloorY => 0f;

        public Vector3 Direction { get; protected set; }
        public float Travelled { get; protected set; }
        public BreakableObstacleBase Obstacle { get; protected set; }

        // False until Launch: a thrown object added ahead of time stays put and doesn't use up its range.
        public bool Launched { get; private set; }

        Vector3 launchedFrom;

        protected abstract int HitMask { get; }

        protected virtual void Awake()
        {
            if (Obstacle == null)
            {
                Obstacle = GetComponent<BreakableObstacleBase>();
            }
        }

        public virtual void Launch(BreakableObstacleBase obstacle, Transform roomRoot, Vector3 from, Vector3 direction)
        {
            Obstacle = obstacle;
            Direction = direction.normalized;
            transform.SetParent(roomRoot, true);
            transform.position = new Vector3(from.x, Height, from.z);
            launchedFrom = transform.position;
            Travelled = 0f;
            Launched = true;
        }

        protected virtual void Update()
        {
            if (!Launched)
            {
                return;
            }

            // Placed from the launch point each frame rather than nudged along: far from the origin at a very high frame
            // rate, float rounding on every small nudge adds up and a throw would land short of its range.
            Travelled += Speed * Time.deltaTime;
            transform.position = launchedFrom + Direction * Travelled;

            if (CheckCollisions())
            {
                return;
            }

            if (Travelled >= Range)
            {
                Shatter();
            }
        }

        protected virtual bool CheckCollisions()
        {
            foreach (var hit in Physics.OverlapSphere(transform.position, Radius, HitMask))
            {
                if (OnHitCollider(hit))
                {
                    Shatter();
                    return true;
                }
            }

            return false;
        }

        protected virtual bool OnHitCollider(Collider hit)
        {
            if (OnHitTarget(hit))
            {
                return true;
            }

            var other = hit.GetComponentInParent<BreakableObstacleBase>();
            if (other != null && other != Obstacle)
            {
                other.Hit(DamageKind.Throw);
                return true;
            }

            var receiver = hit.GetComponentInParent<IDamageReceiver>();
            if (receiver != null)
            {
                receiver.Hit(transform.position - Direction, 1, DamageKind.Throw);
                return true;
            }

            if (IsWorldGeometry(hit))
            {
                return true;
            }

            return false;
        }

        // Game-specific entity hit check (e.g. Enemy).
        protected virtual bool OnHitTarget(Collider hit) => false;

        // Game-specific world / wall geometry layer check.
        protected virtual bool IsWorldGeometry(Collider hit) => false;

        public virtual void Shatter()
        {
            enabled = false;
            var pos = transform.position;
            transform.position = new Vector3(pos.x, FloorY, pos.z);
            if (Obstacle != null)
            {
                Obstacle.Shatter();
            }
        }
    }
}
