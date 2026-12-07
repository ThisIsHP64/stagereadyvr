using System.Collections.Generic;
using StageReadyVR.Session;
using UnityEngine;

/// <summary>
/// Seats exactly the audience size chosen in the menu, before AudienceManager
/// configures anyone. Rooms with hand placed listeners keep the ones nearest the
/// speaker, hide the rest, and add copies of them at the extra seat anchors when
/// more are wanted. Rooms that spawn listeners from chairs pass the size on to
/// their AudienceSeater.
/// </summary>
[DefaultExecutionOrder(-100)]
public class AudiencePopulator : MonoBehaviour
{
    [Tooltip("Where the speaker stands; seats nearest it fill first")]
    public Transform speakerPoint;
    [Tooltip("Children are empty seat poses for listeners beyond the hand placed ones")]
    public Transform extraSeats;
    [Tooltip("Rooms that spawn listeners on chairs; leave empty in hand placed rooms")]
    public AudienceSeater seater;
    [Tooltip("Tag of the hand placed listeners")]
    public string npcTag = "AudienceNPC";

    /// <summary>How many listeners this room ended up with, after the room's own limits.</summary>
    public int SeatedCount { get; private set; }

    void Awake()
    {
        Venue venue = VenueCatalog.ForScene(gameObject.scene.name) ?? SessionSettings.Current.Venue;
        Populate(SessionSettings.Current.AudienceSizeFor(venue));
    }

    /// <summary>Seats the given number of listeners. Public so editor previews can show any size.</summary>
    public void Populate(int wanted)
    {
        if (seater != null)
        {
            seater.maxNPCs = wanted;
            seater.seatOrigin = speakerPoint;
            SeatedCount = wanted;
            return;
        }

        List<GameObject> placed = FindPlaced();
        var seats = new List<Transform>();
        foreach (GameObject npc in placed) seats.Add(npc.transform);
        if (extraSeats != null)
            foreach (Transform anchor in extraSeats) seats.Add(anchor);

        if (placed.Count == 0)
        {
            Debug.LogWarning("[AudiencePopulator] No listeners tagged " + npcTag + " to seat or copy.");
            return;
        }

        Vector3 origin = speakerPoint != null ? speakerPoint.position : transform.position;
        var distances = new List<float>(seats.Count);
        foreach (Transform seat in seats) distances.Add(FlatDistance(seat.position, origin));
        var chosen = new HashSet<int>(AudiencePlanner.ChooseSeats(distances, wanted));

        int copies = 0;
        for (int i = 0; i < seats.Count; i++)
        {
            bool fill = chosen.Contains(i);
            if (i < placed.Count)
            {
                placed[i].SetActive(fill);
                continue;
            }
            if (!fill) continue;

            // copies of the hand placed listeners keep their look, animator and look-at wiring
            GameObject template = placed[(i * 7 + copies) % placed.Count];
            GameObject copy = Instantiate(template, seats[i].position, seats[i].rotation, template.transform.parent);
            copy.name = template.name + " (extra " + (++copies) + ")";
            copy.SetActive(true);
        }
        SeatedCount = chosen.Count;
    }

    List<GameObject> FindPlaced()
    {
        var result = new List<GameObject>();
        // inactive listeners count too, so repeated previews can grow the room again
        foreach (Transform t in FindObjectsOfType<Transform>(true))
        {
            if (t.gameObject.scene != gameObject.scene || !t.CompareTag(npcTag)) continue;
            if (extraSeats != null && t.IsChildOf(extraSeats)) continue;
            if (t.name.Contains("(extra ")) continue;
            result.Add(t.gameObject);
        }
        // the object search has no fixed order, so hierarchy order keeps the room the same every run
        result.Sort((a, b) =>
        {
            int byIndex = a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex());
            return byIndex != 0 ? byIndex : string.CompareOrdinal(a.name, b.name);
        });
        return result;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
