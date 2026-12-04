using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Reusable actor health, invulnerability window, knockback vector/timer, stun timer,
    /// and hit-flash bookkeeping. Pure state object that ticks with <see cref="Step"/>.
    /// </summary>
    public sealed class HealthState
    {
        /// <summary>
        /// Health with maxHp (at least 1), starting full or at initialHp (clamped).
        /// </summary>
        public HealthState(int maxHp = 1, int? initialHp = null)
        {
            MaxHp = Mathf.Max(1, maxHp);
            Hp = Mathf.Clamp(initialHp ?? MaxHp, 0, MaxHp);
        }

        /// <summary>
        /// The most hit points it can have, at least 1.
        /// </summary>
        public int MaxHp { get; private set; }
        /// <summary>
        /// Hit points now, from 0 to MaxHp.
        /// </summary>
        public int Hp { get; private set; }
        /// <summary>
        /// Whether any hit points are left.
        /// </summary>
        public bool Alive => Hp > 0;

        /// <summary>
        /// Seconds of invulnerability left.
        /// </summary>
        public float InvulnTimer { get; private set; }
        /// <summary>
        /// Whether hits are ignored right now.
        /// </summary>
        public bool IsInvulnerable => InvulnTimer > 0f;

        /// <summary>
        /// Seconds of knockback left.
        /// </summary>
        public float KnockTimer { get; private set; }
        /// <summary>
        /// The velocity to move at while knocked back.
        /// </summary>
        public Vector3 KnockVelocity { get; private set; }
        /// <summary>
        /// Whether a knockback is under way.
        /// </summary>
        public bool IsKnockedBack => KnockTimer > 0f;

        /// <summary>
        /// Seconds of stun left.
        /// </summary>
        public float StunTimer { get; private set; }
        /// <summary>
        /// Whether it is stunned.
        /// </summary>
        public bool IsStunned => StunTimer > 0f;

        /// <summary>
        /// Seconds of hit flash left.
        /// </summary>
        public float FlashTimer { get; private set; }
        /// <summary>
        /// The colour of the current hit flash.
        /// </summary>
        public Color FlashColor { get; private set; } = Color.white;
        /// <summary>
        /// Whether a hit flash is showing.
        /// </summary>
        public bool IsFlashing => FlashTimer > 0f;
        /// <summary>
        /// True for the one Step in which the flash ran out, so the game can put its colours back.
        /// </summary>
        public bool FlashJustEnded { get; private set; }

        /// <summary>
        /// Configures MaxHp and either refills or clamps current Hp.
        /// </summary>
        public void Configure(int maxHp, bool refill = true)
        {
            MaxHp = Mathf.Max(1, maxHp);
            Hp = refill ? MaxHp : Mathf.Clamp(Hp, 0, MaxHp);
        }

        /// <summary>
        /// Changes MaxHp (at least 1), clamping Hp, or filling it with refill.
        /// </summary>
        public void SetMaxHp(int maxHp, bool refill = false)
        {
            Configure(maxHp, refill);
        }

        /// <summary>
        /// Sets Hp, clamped to 0..MaxHp.
        /// </summary>
        public void SetHp(int hp)
        {
            Hp = Mathf.Clamp(hp, 0, MaxHp);
        }

        /// <summary>
        /// Adds hit points up to MaxHp. Returns Hp; a non-positive amount changes nothing.
        /// </summary>
        public int Heal(int amount)
        {
            if (amount <= 0) return Hp;
            Hp = Mathf.Min(MaxHp, Hp + amount);
            return Hp;
        }

        /// <summary>
        /// Applies raw damage (honoring invulnerability when checkInvuln is true). Returns true if damage was dealt
        /// (actor was alive and not invulnerable).
        /// </summary>
        public bool TakeDamage(int amount, float invulnSeconds = 0f, bool checkInvuln = true)
        {
            if (!Alive || amount <= 0) return false;
            if (checkInvuln && IsInvulnerable) return false;

            Hp = Mathf.Max(0, Hp - amount);
            if (invulnSeconds > 0f)
            {
                InvulnTimer = Mathf.Max(InvulnTimer, invulnSeconds);
            }

            return true;
        }

        /// <summary>
        /// Applies damage, invulnerability, and horizontal (XZ) knockback away from sourcePos.
        /// </summary>
        public bool TakeHit(
            int amount,
            Vector3 victimPos,
            Vector3 sourcePos,
            float knockSpeed = 0f,
            float knockSeconds = 0f,
            float invulnSeconds = 0f,
            bool checkInvuln = true)
        {
            if (!TakeDamage(amount, invulnSeconds, checkInvuln))
            {
                return false;
            }

            if (knockSpeed > 0f || knockSeconds > 0f)
            {
                ApplyKnockbackFrom(victimPos, sourcePos, knockSpeed, knockSeconds);
            }

            return true;
        }

        /// <summary>
        /// Makes hits ignored for at least seconds (an existing longer window is kept).
        /// </summary>
        public void GrantInvulnerability(float seconds)
        {
            InvulnTimer = Mathf.Max(InvulnTimer, Mathf.Max(0f, seconds));
        }

        /// <summary>
        /// Ends invulnerability now.
        /// </summary>
        public void ClearInvulnerability()
        {
            InvulnTimer = 0f;
        }

        /// <summary>
        /// Starts a knockback at velocity for duration seconds.
        /// </summary>
        public void ApplyKnockback(Vector3 velocity, float duration)
        {
            KnockVelocity = velocity;
            KnockTimer = Mathf.Max(0f, duration);
        }

        /// <summary>
        /// Knocks back away from a source, flat on the ground.
        /// </summary>
        /// <param name="victimPos">Where the one hit stands.</param>
        /// <param name="sourcePos">Where the hit came from.</param>
        /// <param name="speed">How fast to move away.</param>
        /// <param name="duration">How long; 0 keeps the current KnockTimer.</param>
        /// <returns>The knockback velocity (zero when the two positions are the same on the ground).</returns>
        public Vector3 ApplyKnockbackFrom(Vector3 victimPos, Vector3 sourcePos, float speed, float duration = 0f)
        {
            Vector3 dir = FlatDirectionAway(victimPos, sourcePos);
            Vector3 velocity = dir * speed;
            KnockVelocity = velocity;
            if (duration > 0f)
            {
                KnockTimer = duration;
            }

            return velocity;
        }

        /// <summary>
        /// Ends a knockback now and zeroes its velocity.
        /// </summary>
        public void ClearKnockback()
        {
            KnockTimer = 0f;
            KnockVelocity = Vector3.zero;
        }

        /// <summary>
        /// Stuns for at least seconds (an existing longer stun is kept). Non-positive does nothing.
        /// </summary>
        public void Stun(float seconds)
        {
            if (seconds > 0f)
            {
                StunTimer = Mathf.Max(StunTimer, seconds);
            }
        }

        /// <summary>
        /// Ends a stun now.
        /// </summary>
        public void ClearStun()
        {
            StunTimer = 0f;
        }

        /// <summary>
        /// Starts a hit flash of this colour.
        /// </summary>
        public void TriggerFlash(Color color, float duration = 0.12f)
        {
            FlashColor = color;
            FlashTimer = Mathf.Max(0f, duration);
            FlashJustEnded = false;
        }

        /// <summary>
        /// Ends a hit flash now, without reporting FlashJustEnded.
        /// </summary>
        public void ClearFlash()
        {
            FlashTimer = 0f;
            FlashJustEnded = false;
        }

        /// <summary>
        /// Advances invulnerability, knockback, stun, and hit-flash timers by deltaTime.
        /// </summary>
        public void Step(float deltaTime)
        {
            FlashJustEnded = false;
            if (deltaTime <= 0f) return;

            if (InvulnTimer > 0f)
            {
                InvulnTimer = Mathf.Max(0f, InvulnTimer - deltaTime);
            }

            if (KnockTimer > 0f)
            {
                KnockTimer = Mathf.Max(0f, KnockTimer - deltaTime);
                if (KnockTimer <= 0f)
                {
                    KnockVelocity = Vector3.zero;
                }
            }

            if (StunTimer > 0f)
            {
                StunTimer = Mathf.Max(0f, StunTimer - deltaTime);
            }

            if (FlashTimer > 0f)
            {
                FlashTimer = Mathf.Max(0f, FlashTimer - deltaTime);
                if (FlashTimer <= 0f)
                {
                    FlashJustEnded = true;
                }
            }
        }

        /// <summary>
        /// Blink visibility during invulnerability (true when visible on this frame, always true when not
        /// invulnerable).
        /// </summary>
        public bool ShouldRenderVisible(float blinkHz = 10f)
        {
            if (InvulnTimer <= 0f || blinkHz <= 0f) return true;
            return Mathf.FloorToInt(InvulnTimer * blinkHz) % 2 == 0;
        }

        /// <summary>
        /// The unit direction from source to victim on the ground (y ignored), or zero when they're in the same spot.
        /// </summary>
        public static Vector3 FlatDirectionAway(Vector3 victimPos, Vector3 sourcePos)
        {
            Vector3 away = victimPos - sourcePos;
            away.y = 0f;
            return away.sqrMagnitude > 0.000001f ? away.normalized : Vector3.zero;
        }
    }
}
