using System;
using UnityEngine;
using Supermarket.Config;

namespace Supermarket.Core
{
    /// <summary>
    /// Business-day clock. A day runs from 6:00 AM to 10:00 PM in five real
    /// minutes by default. When the timer reaches closing time the clock stops
    /// and raises DayEnding; it only advances again after the player confirms
    /// the daily report.
    /// </summary>
    public class GameClock : MonoBehaviour
    {
        const int OpeningHour = 6;
        float BusinessHours { get { return config == null ? 16f : Mathf.Max(1f, config.businessHoursPerDay); } }

        public GameConfig config;

        float _elapsedSeconds;
        int _day = 1;

        public event Action<int> DayChanged;
        public event Action<int> DayEnding;

        public int Day { get { return _day; } }
        public int BusinessDay { get { return _day; } }
        public float ElapsedSeconds { get { return _elapsedSeconds; } }
        public bool IsPaused { get; private set; }
        public bool DayEnded { get; private set; }

        public float DayProgress
        {
            get
            {
                if (config == null) return 0f;
                return Mathf.Clamp01(_elapsedSeconds / config.DayLengthSeconds);
            }
        }

        public DateTime CurrentDate
        {
            get
            {
                if (config == null) return new DateTime(2026, 1, 1);
                return new DateTime(config.startYear, config.startMonth, config.startDay).AddDays(_day - 1);
            }
        }

        public string DateText { get { return CurrentDate.ToString("MM/dd/yyyy"); } }

        /// <summary>In-game time of day, mapped across the 6 AM - 10 PM business day.</summary>
        public string TimeText
        {
            get
            {
                int totalMinutes = Mathf.RoundToInt(BusinessHours * 60f);
                int minutes = Mathf.RoundToInt(DayProgress * totalMinutes);
                minutes = Mathf.Clamp(minutes, 0, totalMinutes);
                int hour24 = OpeningHour + minutes / 60;
                int hour12 = hour24 % 12 == 0 ? 12 : hour24 % 12;
                return hour12 + ":" + (minutes % 60).ToString("00") + (hour24 < 12 ? " AM" : " PM");
            }
        }

        void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>Advances the clock by a supplied delta; used by Update and tests.</summary>
        public void Tick(float deltaTime)
        {
            if (config == null || IsPaused || DayEnded || deltaTime <= 0f) return;
            _elapsedSeconds += deltaTime;

            if (_elapsedSeconds < config.DayLengthSeconds) return;

            _elapsedSeconds = config.DayLengthSeconds;
            DayEnded = true;
            IsPaused = true;

            if (DayEnding != null) DayEnding(_day);
        }

        /// <summary>
        /// Used by the daily report UI. Advances the day, resets the timer and
        /// resumes simulation once the player chooses to continue.
        /// </summary>
        public void BeginNextDay()
        {
            if (!DayEnded) return;

            DayEnded = false;
            IsPaused = false;
            _elapsedSeconds = 0f;
            _day++;

            if (DayChanged != null) DayChanged(_day);
        }

        /// <summary>Legacy direct advance used by tests and editor tooling.</summary>
        public void AdvanceDay()
        {
            _day++;
            _elapsedSeconds = 0f;
            DayEnded = false;
            IsPaused = false;

            if (DayChanged != null) DayChanged(_day);
        }

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
        }

        public void Restore(int day, float elapsedSeconds, bool dayEnded = false)
        {
            _day = Mathf.Max(1, day);
            _elapsedSeconds = Mathf.Max(0f, elapsedSeconds);
            DayEnded = dayEnded;
            IsPaused = dayEnded;

            if (dayEnded && config != null) _elapsedSeconds = config.DayLengthSeconds;
        }
    }
}
