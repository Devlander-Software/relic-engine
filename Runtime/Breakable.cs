using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// A kind of damage an actor or projectile deals to obstacles and enemies. The engine defines one, Throw, which
    /// ThrownObstacleBase deals when a thrown object lands. A game defines its own, usually as static readonly fields:
    /// public static readonly DamageKind Sword = new DamageKind(0, "Sword"); Kinds are equal when their ids are; ids
    /// from 0 up are the game's, and Throw's is -1. default(DamageKind) has id 0, so a game's first kind is what an
    /// unset value means.
    /// </summary>
    public readonly struct DamageKind : IEquatable<DamageKind>
    {
        /// <summary>
        /// A kind of damage with a game-chosen id (0 and up; the engine uses negative ids) and a name for logs.
        /// </summary>
        public DamageKind(int id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>
        /// The id that identifies the kind: two kinds are equal when their ids are.
        /// </summary>
        public int Id { get; }
        /// <summary>
        /// A name for logs and ToString.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// A thrown object hitting something (ThrownObstacleBase).
        /// </summary>
        public static readonly DamageKind Throw = new DamageKind(-1, "Throw");

        /// <summary>
        /// Equal when the ids are.
        /// </summary>
        public bool Equals(DamageKind other) => Id == other.Id;
        /// <summary>
        /// Equal when the other is a DamageKind with the same id.
        /// </summary>
        public override bool Equals(object obj) => obj is DamageKind other && Equals(other);
        /// <summary>
        /// The id.
        /// </summary>
        public override int GetHashCode() => Id;
        /// <summary>
        /// Equal when the ids are.
        /// </summary>
        public static bool operator ==(DamageKind a, DamageKind b) => a.Id == b.Id;
        /// <summary>
        /// Different when the ids are.
        /// </summary>
        public static bool operator !=(DamageKind a, DamageKind b) => a.Id != b.Id;
        /// <summary>
        /// The name, or "damage &lt;id&gt;" without one.
        /// </summary>
        public override string ToString() => string.IsNullOrEmpty(Name) ? $"damage {Id}" : Name;
    }

    /// <summary>
    /// An obstacle or entity in the world that can be lifted, held above an actor's head, and thrown.
    /// </summary>
    public interface ILiftable
    {
        /// <summary>
        /// Whether it can be picked up at all.
        /// </summary>
        bool Liftable { get; }
        /// <summary>
        /// What the actor needs to lift it (a verb or item condition).
        /// </summary>
        string LiftCondition { get; }
        /// <summary>
        /// Picks it up and carries it at holder.
        /// </summary>
        void Lift(Transform holder);
    }

    /// <summary>
    /// An obstacle that reacts to incoming damage and can be broken or shattered.
    /// </summary>
    public interface IBreakableObstacle
    {
        /// <summary>
        /// Whether this kind of damage breaks it.
        /// </summary>
        bool BreaksFrom(DamageKind damage);
        /// <summary>
        /// Hits it with damage. True when it broke.
        /// </summary>
        bool Hit(DamageKind damage);
        /// <summary>
        /// Breaks it now.
        /// </summary>
        void Shatter();
    }

    /// <summary>
    /// Receiver interface for anything that can be damaged by a thrown projectile or attack.
    /// </summary>
    public interface IDamageReceiver
    {
        /// <summary>
        /// Takes damage of a kind from a position (for knockback direction).
        /// </summary>
        void Hit(Vector3 fromPosition, int damage, DamageKind kind);
    }

    /// <summary>
    /// Base class for solid tile obstacles that react to specific tools / damage types or can be lifted.
    /// </summary>
    public abstract class BreakableObstacleBase : MonoBehaviour, ILiftable, IBreakableObstacle
    {
        /// <summary>
        /// Whether it can be picked up. False by default.
        /// </summary>
        public virtual bool Liftable => false;
        /// <summary>
        /// What the actor needs to lift it. "lift" (a verb the game defines) by default.
        /// </summary>
        public virtual string LiftCondition => "lift";
        /// <summary>
        /// Where it sits relative to the holder while carried: above the head by default.
        /// </summary>
        public virtual Vector3 CarryOffset => new Vector3(0f, 1.55f, 0f);

        /// <summary>
        /// Held above the player's head: its collider (3D or 2D) is disabled and it is parented to the holder.
        /// </summary>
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

        /// <summary>
        /// Whether this kind of damage breaks it, such as a bomb for a cracked wall.
        /// </summary>
        public abstract bool BreaksFrom(DamageKind damage);

        /// <summary>
        /// Returns whether it broke from this damage.
        /// </summary>
        public virtual bool Hit(DamageKind damage)
        {
            if (!BreaksFrom(damage))
            {
                return false;
            }

            Shatter();
            return true;
        }

        /// <summary>
        /// Breaks the obstacle, marks persistent state if applicable, and destroys the game object.
        /// </summary>
        public virtual void Shatter()
        {
            OnShatter();
            Persistent.MarkDone(gameObject);
            Destroy(gameObject);
        }

        /// <summary>
        /// Game-specific visual/audio feedback and item drops.
        /// </summary>
        protected virtual void OnShatter() { }
    }

    /// <summary>
    /// Base class for a lifted obstacle in flight. It flies straight until it hits a target, obstacle, or exceeds its
    /// range, then shatters. On the XZ plane it flies at Height above the floor and finds what it hits with 3D physics.
    /// On the XY plane (2D games) it flies in the room's plane from where it was thrown, and finds 2D colliders as well
    /// as 3D ones.
    /// </summary>
    public abstract class ThrownObstacleBase : MonoBehaviour
    {
        protected virtual float Speed => 11f;
        protected virtual float Range => 5f;
        protected virtual float Radius => 0.45f;
        /// <summary>
        /// The height above y = 0 it flies at, on the XZ plane only.
        /// </summary>
        protected virtual float Height => 0.8f;
        /// <summary>
        /// The floor it drops to when it shatters, on the XZ plane only.
        /// </summary>
        protected virtual float FloorY => 0f;

        /// <summary>
        /// The plane a throw flies on, read at Launch. RoomGrid.Current's plane unless a game overrides it.
        /// </summary>
        protected virtual RoomPlane Plane => RoomGrid.Current.Plane;

        /// <summary>
        /// The plane this throw flies on, set by Launch.
        /// </summary>
        public RoomPlane FlightPlane { get; private set; } = RoomPlane.XZ;

        /// <summary>
        /// The direction it flies in.
        /// </summary>
        public Vector3 Direction { get; protected set; }
        /// <summary>
        /// How far it has flown since Launch.
        /// </summary>
        public float Travelled { get; protected set; }
        /// <summary>
        /// The obstacle being thrown, which shatters when the flight ends.
        /// </summary>
        public BreakableObstacleBase Obstacle { get; protected set; }

        /// <summary>
        /// False until Launch: a thrown object added ahead of time stays put and doesn't use up its range.
        /// </summary>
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

        /// <summary>
        /// Starts the flight.
        /// </summary>
        /// <param name="obstacle">The lifted obstacle being thrown.</param>
        /// <param name="roomRoot">The room it flies in; it is parented there.</param>
        /// <param name="from">Where it leaves from. On XZ it flies at Height above the floor; on XY it flies from here.</param>
        /// <param name="direction">Which way it flies (normalized), in the room's plane.</param>
        public virtual void Launch(BreakableObstacleBase obstacle, Transform roomRoot, Vector3 from, Vector3 direction)
        {
            Obstacle = obstacle;
            Direction = direction.normalized;
            FlightPlane = Plane;
            transform.SetParent(roomRoot, true);
            transform.position = FlightPlane == RoomPlane.XY ? from : new Vector3(from.x, Height, from.z);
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

        /// <summary>
        /// Looks for something to hit where it is now, and shatters on the first hit. On XY, 2D colliders are checked
        /// first, then 3D ones.
        /// </summary>
        /// <returns>Whether it hit something (and shattered).</returns>
        protected virtual bool CheckCollisions()
        {
            if (FlightPlane == RoomPlane.XY)
            {
                foreach (var hit in Physics2D.OverlapCircleAll(transform.position, Radius, HitMask))
                {
                    if (hit != null && OnHitCollider2D(hit))
                    {
                        Shatter();
                        return true;
                    }
                }
            }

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

        /// <summary>
        /// Handles touching a 3D collider: the game's target check, another breakable, an IDamageReceiver, then world
        /// geometry.
        /// </summary>
        /// <returns>Whether the flight ends here.</returns>
        protected virtual bool OnHitCollider(Collider hit)
        {
            if (OnHitTarget(hit))
            {
                return true;
            }

            return HitBreakableOrReceiver(hit) || IsWorldGeometry(hit);
        }

        /// <summary>
        /// Handles touching a 2D collider (XY plane): the same checks as OnHitCollider, through OnHitTarget2D and
        /// IsWorldGeometry2D.
        /// </summary>
        /// <returns>Whether the flight ends here.</returns>
        protected virtual bool OnHitCollider2D(Collider2D hit)
        {
            if (OnHitTarget2D(hit))
            {
                return true;
            }

            return HitBreakableOrReceiver(hit) || IsWorldGeometry2D(hit);
        }

        // Breaks another breakable or damages a receiver on the collider's object or a parent of it.
        bool HitBreakableOrReceiver(Component hit)
        {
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

            return false;
        }

        /// <summary>
        /// Game-specific entity hit check (e.g. Enemy).
        /// </summary>
        protected virtual bool OnHitTarget(Collider hit) => false;

        /// <summary>
        /// Game-specific world / wall geometry layer check.
        /// </summary>
        protected virtual bool IsWorldGeometry(Collider hit) => false;

        /// <summary>
        /// Game-specific entity hit check for 2D colliders (XY plane).
        /// </summary>
        protected virtual bool OnHitTarget2D(Collider2D hit) => false;

        /// <summary>
        /// Game-specific world / wall geometry check for 2D colliders (XY plane).
        /// </summary>
        protected virtual bool IsWorldGeometry2D(Collider2D hit) => false;

        /// <summary>
        /// Ends the flight and shatters the obstacle. On XZ it drops to the floor first; on XY it stays where it is.
        /// </summary>
        public virtual void Shatter()
        {
            enabled = false;
            if (FlightPlane != RoomPlane.XY)
            {
                var pos = transform.position;
                transform.position = new Vector3(pos.x, FloorY, pos.z);
            }

            if (Obstacle != null)
            {
                Obstacle.Shatter();
            }
        }
    }
}
