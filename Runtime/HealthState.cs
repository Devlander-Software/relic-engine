using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Reusable actor health, invulnerability window, knockback vector/timer, stun timer,
    /// and hit-flash bookkeeping. Pure state object that ticks with <see cref="Step"/>.
    /// </summary>
    public sealed class HealthState
    {
        public HealthState(int maxHp = 1, int? initialHp = null)
        {
            MaxHp = Mathf.Max(1, maxHp);
            Hp = Mathf.Clamp(initialHp ?? MaxHp, 0, MaxHp);
        }

        public int MaxHp { get; private set; }
        public int Hp { get; private set; }
        public bool Alive => Hp > 0;

        public float InvulnTimer { get; private set; }
        public bool IsInvulnerable => InvulnTimer > 0f;

        public float KnockTimer { get; private set; }
        public Vector3 KnockVelocity { get; private set; }
        public bool IsKnockedBack => KnockTimer > 0f;

        public float StunTimer { get; private set; }
        public bool IsStunned => StunTimer > 0f;

        public float FlashTimer { get; private set; }
        public Color FlashColor { get; private set; } = Color.white;
        public bool IsFlashing => FlashTimer > 0f;
        public bool FlashJustEnded { get; private set; }

        // Configures MaxHp and either refills or clamps current Hp.
        public void Configure(int maxHp, bool refill = true)
        {
            MaxHp = Mathf.Max(1, maxHp);
            Hp = refill ? MaxHp : Mathf.Clamp(Hp, 0, MaxHp);
        }

        public void SetMaxHp(int maxHp, bool refill = false)
        {
            Configure(maxHp, refill);
        }

        public void SetHp(int hp)
        {
            Hp = Mathf.Clamp(hp, 0, MaxHp);
        }

        public int Heal(int amount)
        {
            if (amount <= 0) return Hp;
            Hp = Mathf.Min(MaxHp, Hp + amount);
            return Hp;
        }

        // Applies raw damage (honoring invulnerability when checkInvuln is true).
        // Returns true if damage was dealt (actor was alive and not invulnerable).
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

        // Applies damage, invulnerability, and horizontal (XZ) knockback away from sourcePos.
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

        public void GrantInvulnerability(float seconds)
        {
            InvulnTimer = Mathf.Max(InvulnTimer, Mathf.Max(0f, seconds));
        }

        public void ClearInvulnerability()
        {
            InvulnTimer = 0f;
        }

        public void ApplyKnockback(Vector3 velocity, float duration)
        {
            KnockVelocity = velocity;
            KnockTimer = Mathf.Max(0f, duration);
        }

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

        public void ClearKnockback()
        {
            KnockTimer = 0f;
            KnockVelocity = Vector3.zero;
        }

        public void Stun(float seconds)
        {
            if (seconds > 0f)
            {
                StunTimer = Mathf.Max(StunTimer, seconds);
            }
        }

        public void ClearStun()
        {
            StunTimer = 0f;
        }

        public void TriggerFlash(Color color, float duration = 0.12f)
        {
            FlashColor = color;
            FlashTimer = Mathf.Max(0f, duration);
            FlashJustEnded = false;
        }

        public void ClearFlash()
        {
            FlashTimer = 0f;
            FlashJustEnded = false;
        }

        // Advances invulnerability, knockback, stun, and hit-flash timers by deltaTime.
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

        // Blink visibility during invulnerability (true when visible on this frame, always true when not invulnerable).
        public bool ShouldRenderVisible(float blinkHz = 10f)
        {
            if (InvulnTimer <= 0f || blinkHz <= 0f) return true;
            return Mathf.FloorToInt(InvulnTimer * blinkHz) % 2 == 0;
        }

        public static Vector3 FlatDirectionAway(Vector3 victimPos, Vector3 sourcePos)
        {
            Vector3 away = victimPos - sourcePos;
            away.y = 0f;
            return away.sqrMagnitude > 0.000001f ? away.normalized : Vector3.zero;
        }
    }
}
