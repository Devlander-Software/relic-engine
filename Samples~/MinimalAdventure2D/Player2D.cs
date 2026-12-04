using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure2D
{
    // The player: a sprite moved by a Rigidbody2D, top-down (no gravity), so walls, chests and doors stop it. Anything
    // with a transform can be an IActor for doors and chests.
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class Player2D : MonoBehaviour, IActor
    {
        public const float Speed = 5f;

        Rigidbody2D body;
        Vector2 wanted;

        public Rigidbody2D Body => body;

        void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        // Walks: x east, y north, at most one unit of direction. The body takes it on the next physics step.
        public void Move(Vector2 direction)
        {
            wanted = direction.sqrMagnitude > 1f ? direction.normalized : direction;
        }

        void FixedUpdate() => body.linearVelocity = wanted * Speed;

        // Puts the player at a world position on the room's plane, such as where a room was entered.
        public void Place(Vector3 position)
        {
            body.position = position;
            body.linearVelocity = Vector2.zero;
            transform.position = position;
        }
    }
}
