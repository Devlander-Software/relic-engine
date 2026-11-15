using UnityEngine;

namespace Devlander.RelicEngine
{
    // Plays a character's Animator states by name: a looping state that follows what the character is doing, and
    // one-shot states (attack, hurt) that hold for a moment before the loop takes over again. Does nothing when the
    // character has no Animator (placeholder primitives), and skips states the controller doesn't have.
    public class AnimDriver
    {
        const float Blend = 0.08f;

        readonly Animator animator;
        float holdUntil;

        public string Current { get; private set; }
        public bool Active => animator != null;

        public AnimDriver(Transform model)
        {
            animator = model != null ? model.GetComponentInChildren<Animator>() : null;
        }

        public bool Has(string state) => animator != null && animator.HasState(0, Animator.StringToHash(state));

        public void Loop(string state)
        {
            if (animator == null || state == Current || Time.time < holdUntil)
            {
                return;
            }

            Play(state);
        }

        public void OneShot(string state, float seconds)
        {
            if (animator == null)
            {
                return;
            }

            Play(state);
            holdUntil = Time.time + seconds;
        }

        void Play(string state)
        {
            int hash = Animator.StringToHash(state);
            if (!animator.HasState(0, hash))
            {
                return;
            }

            animator.CrossFadeInFixedTime(hash, Blend, 0);
            Current = state;
        }
    }
}
