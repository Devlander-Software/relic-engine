using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Plays a character's Animator states by name: a looping state that follows what the character is doing, and
    /// one-shot states (attack, hurt) that hold for a moment before the loop takes over again. Does nothing when the
    /// character has no Animator (placeholder primitives), and skips states the controller doesn't have.
    /// </summary>
    public class AnimDriver
    {
        const float Blend = 0.08f;

        readonly Animator animator;
        float holdUntil;

        /// <summary>
        /// The state last played, or null before any.
        /// </summary>
        public string Current { get; private set; }
        /// <summary>
        /// Whether the model has an Animator to drive.
        /// </summary>
        public bool Active => animator != null;

        /// <summary>
        /// Drives the first Animator under model, if there is one.
        /// </summary>
        public AnimDriver(Transform model)
        {
            animator = model != null ? model.GetComponentInChildren<Animator>() : null;
        }

        /// <summary>
        /// Whether the controller has a state of this name on its base layer.
        /// </summary>
        public bool Has(string state) => animator != null && animator.HasState(0, Animator.StringToHash(state));

        /// <summary>
        /// Cross-fades to a looping state, unless it's already playing or a one-shot is still holding.
        /// </summary>
        public void Loop(string state)
        {
            if (animator == null || state == Current || Time.time < holdUntil)
            {
                return;
            }

            Play(state);
        }

        /// <summary>
        /// Cross-fades to a state and holds it for seconds before Loop can take over again.
        /// </summary>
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
