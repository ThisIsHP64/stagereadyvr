using System;
using System.Collections.Generic;

namespace StageReadyVR.Session
{
    /// <summary>One practice venue: the scene it loads and how many listeners it can seat.</summary>
    public sealed class Venue
    {
        public Venue(string id, string displayName, string sceneName, int maxAudience, int defaultAudience)
        {
            Id = id;
            DisplayName = displayName;
            SceneName = sceneName;
            MaxAudience = maxAudience;
            DefaultAudience = defaultAudience;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public string SceneName { get; }
        public int MaxAudience { get; }
        public int DefaultAudience { get; }

        /// <summary>A requested size limited to what this venue seats, never below the global minimum.</summary>
        public int ClampAudience(int requested)
        {
            if (requested < VenueCatalog.MinAudience) return VenueCatalog.MinAudience;
            return requested > MaxAudience ? MaxAudience : requested;
        }
    }

    /// <summary>
    /// The venues offered in the menu. Capacities follow the room size: a meeting
    /// table seats ten, the classroom twenty five, the auditorium forty, which is
    /// also the most the headset renders smoothly.
    /// </summary>
    public static class VenueCatalog
    {
        public const int MinAudience = 5;
        public const int MaxAudience = 40;

        public static readonly Venue ConferenceRoom = new Venue("conference", "Conference Room", "Conference Room 01_V2", 10, 6);
        public static readonly Venue UniversityClassroom = new Venue("classroom", "University Classroom", "UniversityClassroom", 25, 15);
        public static readonly Venue Auditorium = new Venue("auditorium", "Auditorium", "Auditorium", 40, 30);

        public static readonly IReadOnlyList<Venue> All = new[] { ConferenceRoom, UniversityClassroom, Auditorium };

        /// <summary>The venue with this id, or null.</summary>
        public static Venue Find(string id)
        {
            foreach (Venue v in All)
                if (string.Equals(v.Id, id, StringComparison.Ordinal)) return v;
            return null;
        }

        /// <summary>The venue that loads this scene, or null.</summary>
        public static Venue ForScene(string sceneName)
        {
            foreach (Venue v in All)
                if (string.Equals(v.SceneName, sceneName, StringComparison.Ordinal)) return v;
            return null;
        }
    }
}
