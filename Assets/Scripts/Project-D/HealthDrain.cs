using UnityEngine;

namespace Ilumisoft.HealthSystem
{
    /// <summary>
    /// Slowly drains the health of the HealthComponent on this object, like a battery running down.
    /// Any heal pauses the drain for a set time, then it picks back up.
    /// Works with Health or any other HealthComponent.
    ///
    /// DIFFICULTY (Follow Difficulty, on by default): the tick follows DifficultyRules. Easy ticks exactly as it is set up here (or by Configure).
    /// Medium ticks 1.5x faster, Hard 2.5x faster ("rapid"). The damage of one tick is NOT doubled on Hard, but in Hard's danger mode every
    /// tick hits 4x. The difficulty's damage multiplier (x0.5 / x1 / x2) is deliberately not applied to the tick.
    /// </summary>
    [AddComponentMenu("Health System/Health Drain")]
    public class HealthDrain : MonoBehaviour
    {
        [SerializeField, Tooltip("The health to drain. Leave empty to use the HealthComponent on this object")]
        HealthComponent health;

        [Header("Drain")]
        [SerializeField, Tooltip("Turns the drain on or off. Can be changed while the game is running")]
        bool drainEnabled = false;

        [SerializeField, Min(0), Tooltip("How much health is lost every tick")]
        float drainAmount = 1f;

        [SerializeField, Min(0.05f), Tooltip("Seconds between ticks")]
        float tickInterval = 1f;

        [SerializeField, Min(0), Tooltip("How long the drain runs after being turned on, in seconds. 0 = keeps draining until turned off")]
        float drainDuration = 0f;

        [Header("Healing")]
        [SerializeField, Min(0), Tooltip("How many seconds the drain stops for after the player is healed")]
        float pauseAfterHeal = 5f;

        [Header("Difficulty")]
        [SerializeField, Tooltip("ON: the tick follows the difficulty (DifficultyRules): Easy = as set up above, Medium ticks 1.5x faster, Hard 2.5x faster, and in Hard's danger mode every tick hits 4x. Leave ON for the player. Turn OFF on anything that is not a player.")]
        bool followDifficulty = true;

        float tickTimer;
        float elapsed;        // time spent actually draining since it was turned on
        float pauseTimer;     // counts down after a heal
        bool wasEnabled;
        bool started;         // ignores the heal Health.Awake does when it sets the starting health

        public bool DrainEnabled { get { return drainEnabled; } set { drainEnabled = value; } }

        /// <summary>
        /// Sets the drain from code (Polarity Shift's rooms use it, so each room can set its own battery drain). Everything else keeps working as before.
        /// </summary>
        public void Configure(float amountPerTick, float secondsBetweenTicks, float pauseSecondsAfterHeal)
        {
            drainAmount = Mathf.Max(0f, amountPerTick);
            tickInterval = Mathf.Max(0.05f, secondsBetweenTicks);
            pauseAfterHeal = Mathf.Max(0f, pauseSecondsAfterHeal);
        }
        public bool IsPaused { get { return pauseTimer > 0f; } }
        public float PauseTimeRemaining { get { return Mathf.Max(0f, pauseTimer); } }

        private void Reset()
        {
            health = GetComponent<HealthComponent>();
        }

        private void Awake()
        {
            if (health == null)
            {
                health = GetComponent<HealthComponent>();
            }
        }

        private void OnEnable()
        {
            if (health != null)
            {
                health.OnHealthChanged += HandleHealthChanged;
            }
        }

        private void OnDisable()
        {
            if (health != null)
            {
                health.OnHealthChanged -= HandleHealthChanged;
            }
        }

        private void Start()
        {
            started = true;
        }

        private void HandleHealthChanged(float change)
        {
            // Only heals (positive changes) pause the drain. The drain's own ticks are negative.
            if (!started || change <= 0f) return;

            pauseTimer = pauseAfterHeal;
            tickTimer = 0f;   // the next tick comes a full interval after the pause ends
        }

        private void Update()
        {
            if (pauseTimer > 0f)
            {
                pauseTimer -= Time.deltaTime;
            }

            if (!drainEnabled)
            {
                wasEnabled = false;
                return;
            }

            // Just got turned on: start a fresh drain
            if (!wasEnabled)
            {
                wasEnabled = true;
                tickTimer = 0f;
                elapsed = 0f;
            }

            if (health == null || !health.IsAlive) return;

            // Healed recently, so no draining yet
            if (pauseTimer > 0f) return;

            elapsed += Time.deltaTime;

            if (drainDuration > 0f && elapsed >= drainDuration)
            {
                drainEnabled = false;   // time's up, the toggle switches itself back off
                return;
            }

            // A faster difficulty fills the tick timer faster, so "Tick Interval" keeps meaning "seconds at Easy speed" and a change of
            // difficulty (or danger mode) takes hold on the very next frame.
            tickTimer += Time.deltaTime * (followDifficulty ? DifficultyRules.TickRateScale : 1f);

            while (tickTimer >= tickInterval)
            {
                tickTimer -= tickInterval;

                // Goes through ApplyDamage, so OnHealthChanged / OnHealthEmpty fire like normal damage
                float damage = followDifficulty ? drainAmount * DifficultyRules.TickDamageScale : drainAmount;
                health.ApplyDamage(damage);

                if (!health.IsAlive) break;
            }
        }
    }
}
