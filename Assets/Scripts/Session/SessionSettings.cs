using System;
using System.Collections.Generic;
using UnityEngine;

namespace StageReadyVR.Session
{
    /// <summary>Key value storage behind the session settings, so tests never touch real player prefs.</summary>
    public interface ISettingsStore
    {
        bool HasKey(string key);
        int GetInt(string key, int fallback);
        string GetString(string key, string fallback);
        void SetInt(string key, int value);
        void SetString(string key, string value);
        void Save();
    }

    public sealed class PlayerPrefsStore : ISettingsStore
    {
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public int GetInt(string key, int fallback) => PlayerPrefs.GetInt(key, fallback);
        public string GetString(string key, string fallback) => PlayerPrefs.GetString(key, fallback);
        public void SetInt(string key, int value) => PlayerPrefs.SetInt(key, value);
        public void SetString(string key, string value) => PlayerPrefs.SetString(key, value);
        public void Save() => PlayerPrefs.Save();
    }

    public sealed class MemorySettingsStore : ISettingsStore
    {
        readonly Dictionary<string, object> values = new Dictionary<string, object>();
        public bool HasKey(string key) => values.ContainsKey(key);
        public int GetInt(string key, int fallback) => values.TryGetValue(key, out object v) && v is int i ? i : fallback;
        public string GetString(string key, string fallback) => values.TryGetValue(key, out object v) && v is string s ? s : fallback;
        public void SetInt(string key, int value) => values[key] = value;
        public void SetString(string key, string value) => values[key] = value;
        public void Save() { }
    }

    /// <summary>
    /// What the menu chose for the next session: venue, length, audience size and
    /// temperament. Every value is validated when read, so a stale or hand edited
    /// pref can never load a missing scene or seat more listeners than a room holds.
    /// The duration and audience mode keys are the ones earlier builds wrote.
    /// </summary>
    public sealed class SessionSettings
    {
        public const string VenueKey = "SessionVenue";
        public const string DurationKey = "SessionDuration";
        public const string AudienceModeKey = "AudienceMode";
        public const string AudienceSizeKey = "AudienceSize";

        public const int MinDurationMinutes = 1;
        public const int MaxDurationMinutes = 10;
        public const int DefaultDurationMinutes = 5;

        static SessionSettings current;

        readonly ISettingsStore store;

        public SessionSettings(ISettingsStore store)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        /// <summary>The settings backed by player prefs, shared by the menu and the session scenes.</summary>
        public static SessionSettings Current => current ?? (current = new SessionSettings(new PlayerPrefsStore()));

        /// <summary>The chosen venue, the conference room when none or an unknown one is stored.</summary>
        public Venue Venue
        {
            get => VenueCatalog.Find(store.GetString(VenueKey, string.Empty)) ?? VenueCatalog.ConferenceRoom;
            set
            {
                if (value == null) throw new ArgumentNullException(nameof(value));
                store.SetString(VenueKey, value.Id);
            }
        }

        public int DurationMinutes
        {
            get => Mathf.Clamp(store.GetInt(DurationKey, DefaultDurationMinutes), MinDurationMinutes, MaxDurationMinutes);
            set => store.SetInt(DurationKey, Mathf.Clamp(value, MinDurationMinutes, MaxDurationMinutes));
        }

        public AudienceChoice AudienceMode
        {
            get
            {
                int raw = store.GetInt(AudienceModeKey, (int)AudienceChoice.Supportive);
                return Enum.IsDefined(typeof(AudienceChoice), raw) ? (AudienceChoice)raw : AudienceChoice.Supportive;
            }
            set => store.SetInt(AudienceModeKey, Enum.IsDefined(typeof(AudienceChoice), value) ? (int)value : 0);
        }

        /// <summary>The audience size for the chosen venue; the venue default until one is picked.</summary>
        public int AudienceSize
        {
            get => AudienceSizeFor(Venue);
            set => store.SetInt(AudienceSizeKey, Venue.ClampAudience(value));
        }

        public int AudienceSizeFor(Venue venue)
        {
            if (venue == null) throw new ArgumentNullException(nameof(venue));
            return store.HasKey(AudienceSizeKey) ? venue.ClampAudience(store.GetInt(AudienceSizeKey, venue.DefaultAudience)) : venue.DefaultAudience;
        }

        public void Save() => store.Save();
    }
}
