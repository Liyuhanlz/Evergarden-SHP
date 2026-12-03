using System.Collections.Generic;
using UnityEngine;

/* Shared lock for player movement: off while anyone holds a lock. */
public static class LocomotionLock
{
    static readonly HashSet<object> owners = new HashSet<object>();

    /* Each provider's enabled state from before the first lock was taken */
    static readonly Dictionary<Behaviour, bool> normalState = new Dictionary<Behaviour, bool>();

    public static bool IsLocked => owners.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        owners.Clear();
        normalState.Clear();
    }

    public static void Lock(object owner, Behaviour[] providers)
    {
        if (providers != null)
        {
            foreach (Behaviour provider in providers)
            {
                if (provider == null) continue;
                if (!normalState.ContainsKey(provider))
                    normalState[provider] = provider.enabled;
                provider.enabled = false;
            }
        }

        owners.Add(owner);
    }

    public static void Unlock(object owner)
    {
        if (!owners.Remove(owner) || owners.Count > 0) return;

        foreach (KeyValuePair<Behaviour, bool> entry in normalState)
            if (entry.Key != null) entry.Key.enabled = entry.Value;

        normalState.Clear();
    }
}
