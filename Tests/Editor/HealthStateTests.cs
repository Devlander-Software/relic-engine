using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    public class HealthStateTests
    {
        [Test]
        public void TakeHit_AppliesDamageInvulnerabilityAndKnockback_ThenDecays()
        {
            var health = new HealthState(6);
            Assert.AreEqual(6, health.Hp);
            Assert.IsTrue(health.Alive);

            bool hit = health.TakeHit(
                amount: 2,
                victimPos: new Vector3(3f, 0f, 0f),
                sourcePos: new Vector3(1f, 0f, 0f),
                knockSpeed: 7f,
                knockSeconds: 0.2f,
                invulnSeconds: 1.0f);

            Assert.IsTrue(hit);
            Assert.AreEqual(4, health.Hp);
            Assert.IsTrue(health.IsInvulnerable);
            Assert.IsTrue(health.IsKnockedBack);
            Assert.That(health.KnockVelocity.x, Is.EqualTo(7f).Within(0.001f));

            // Subsequent hit during invulnerability is rejected unless checkInvuln is false.
            Assert.IsFalse(health.TakeDamage(1, invulnSeconds: 1f, checkInvuln: true));
            Assert.AreEqual(4, health.Hp);
            Assert.IsTrue(health.TakeDamage(1, invulnSeconds: 1f, checkInvuln: false));
            Assert.AreEqual(3, health.Hp);

            health.Step(0.25f);
            Assert.IsFalse(health.IsKnockedBack);
            Assert.AreEqual(Vector3.zero, health.KnockVelocity);
            Assert.IsTrue(health.IsInvulnerable);

            health.Step(0.8f);
            Assert.IsFalse(health.IsInvulnerable);
            Assert.IsTrue(health.ShouldRenderVisible());
        }

        [Test]
        public void HealAndSetMaxHp_ClampCorrectly()
        {
            var health = new HealthState(6);
            health.TakeDamage(4, checkInvuln: false);
            Assert.AreEqual(2, health.Hp);

            health.Heal(2);
            Assert.AreEqual(4, health.Hp);
            health.Heal(10);
            Assert.AreEqual(6, health.Hp);

            health.TakeDamage(3, checkInvuln: false);
            health.SetMaxHp(8, refill: false);
            Assert.AreEqual(8, health.MaxHp);
            Assert.AreEqual(3, health.Hp);

            health.SetMaxHp(9, refill: true);
            Assert.AreEqual(9, health.MaxHp);
            Assert.AreEqual(9, health.Hp);
        }

        [Test]
        public void StunAndFlash_TrackTimersAndFlashJustEnded()
        {
            var health = new HealthState(3);
            health.Stun(0.3f);
            health.TriggerFlash(Color.cyan, 0.12f);

            Assert.IsTrue(health.IsStunned);
            Assert.IsTrue(health.IsFlashing);
            Assert.AreEqual(Color.cyan, health.FlashColor);
            Assert.IsFalse(health.FlashJustEnded);

            health.Step(0.15f);
            Assert.IsFalse(health.IsFlashing);
            Assert.IsTrue(health.FlashJustEnded);
            Assert.IsTrue(health.IsStunned);

            health.Step(0.2f);
            Assert.IsFalse(health.FlashJustEnded);
            Assert.IsFalse(health.IsStunned);
        }
    }
}
