using System.Collections.Generic;
using UnityEngine;

/* One pen in the barn interior. Animals brought in for the night stand
   at its spots until morning. */
public class BarnPen : MonoBehaviour
{
    public static readonly List<BarnPen> All = new List<BarnPen>();

    [Tooltip("Animals whose GameObject name contains any of these belong in this pen")]
    public string[] nameKeywords = new string[0];

    [Tooltip("Where each animal stands, blue Z = the way it faces")]
    public List<Transform> spots = new List<Transform>();

    [Tooltip("Spots at a trough or hay rack -- animals there sometimes eat")]
    public List<Transform> eatingSpots = new List<Transform>();

    private readonly Dictionary<Transform, AnimalWander> taken = new Dictionary<Transform, AnimalWander>();

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); taken.Clear(); }

    public bool Accepts(AnimalWander animal)
    {
        string n = animal.name.ToLowerInvariant();
        foreach (string k in nameKeywords)
            if (!string.IsNullOrEmpty(k) && n.Contains(k.ToLowerInvariant())) return true;
        return false;
    }

    public bool IsEatingSpot(Transform spot) => eatingSpots.Contains(spot);

    /* Reserves a free spot in this animal's pen, or returns null. */
    public static Transform Claim(AnimalWander animal, out BarnPen pen)
    {
        pen = null;
        foreach (BarnPen p in All)
        {
            if (!p.Accepts(animal)) continue;
            foreach (Transform s in p.spots)
            {
                if (s == null) continue;
                if (p.taken.TryGetValue(s, out AnimalWander who) && who != null && who != animal) continue;
                p.taken[s] = animal;
                pen = p;
                return s;
            }
        }
        return null;
    }

    public static void Release(AnimalWander animal)
    {
        foreach (BarnPen p in All)
        {
            List<Transform> mine = new List<Transform>();
            foreach (var kv in p.taken)
                if (kv.Value == animal) mine.Add(kv.Key);
            foreach (Transform s in mine) p.taken.Remove(s);
        }
    }
}
