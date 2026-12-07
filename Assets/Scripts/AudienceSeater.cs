using UnityEngine;
using System.Collections.Generic;

public class AudienceSeater : MonoBehaviour
{
    public GameObject[] npcPrefabs;
    public Transform chairParent;
    public Transform speakerTarget;
    public RuntimeAnimatorController fallbackController;
    public int maxNPCs = 40;
    [Tooltip("Seats nearest this point fill first; when empty the audience spreads over the whole room")]
    public Transform seatOrigin;
    public float xOffset = 0f;
    public float yOffset = 0.3f;
    public float zOffset = 0f;

    void Start()
    {
        SpawnAudience();
    }

    //void Update()
    //{
    //    if (Input.GetKeyDown(KeyCode.Space))
    //    {
    //        foreach (Transform child in transform)
    //            Destroy(child.gameObject);
    //        SpawnAudience();
    //    }
    //}

    // nearest seats first when a speaker point is known, otherwise an even spread
    List<int> PickSeats(List<Transform> seats)
    {
        int total = seats.Count;
        int spawnCount = Mathf.Min(maxNPCs, total);
        var picks = new List<int>();
        if (spawnCount <= 0) return picks;

        if (seatOrigin != null)
        {
            var distances = new List<float>(total);
            Vector3 origin = seatOrigin.position;
            foreach (Transform seat in seats) distances.Add(Vector3.Distance(seat.position, origin));
            return StageReadyVR.Session.AudiencePlanner.ChooseSeats(distances, spawnCount);
        }

        float step = (float)total / spawnCount;
        for (int i = 0; i < spawnCount; i++) picks.Add(Mathf.FloorToInt(i * step));
        return picks;
    }

    void SpawnAudience()
    {
        if (npcPrefabs.Length == 0 || chairParent == null) return;

        //AudienceManager am = FindObjectOfType<AudienceManager>();
        //Debug.Log("AudienceManager found: " + (am != null));
        //Debug.Log("AudienceMode: " + (am != null ? am.audienceMode.ToString() : "NULL"));


        AudienceManager am = FindObjectOfType<AudienceManager>();

        List<Transform> validSeats = new List<Transform>();
        foreach (Transform seat in chairParent.GetComponentsInChildren<Transform>())
        {
            if (seat != chairParent && seat.name.StartsWith("Chair_01"))
                validSeats.Add(seat);
        }

        List<int> picks = PickSeats(validSeats);

        for (int i = 0; i < picks.Count; i++)
        {
            Transform seat = validSeats[picks[i]];

            GameObject prefab = npcPrefabs[i % npcPrefabs.Length];
            Vector3 seatPos = seat.position + new Vector3(xOffset, yOffset, zOffset);
            GameObject npc = Instantiate(prefab, seatPos, seat.rotation);
            npc.transform.SetParent(transform);

            Animator animator = npc.GetComponent<Animator>();
            if (animator != null)
            {
                //animator.runtimeAnimatorController = am != null ? am.GetController() : fallbackController;
                animator.applyRootMotion = false;
            }

            LookAtTarget look = npc.GetComponent<LookAtTarget>();
            if (look != null)
            {
                look.target = speakerTarget;
                foreach (Transform t in npc.GetComponentsInChildren<Transform>())
                {
                    if (t.name.Contains("Head"))
                    {
                        look.neckBone = t;
                        break;
                    }
                }
            }
            AudienceBehaviorController abc = npc.GetComponent<AudienceBehaviorController>();
            if (abc == null)
                abc = npc.AddComponent<AudienceBehaviorController>();
        }
        if (am != null)
            am.ApplyAudienceMode(GetComponentsInChildren<Animator>());
    }
}