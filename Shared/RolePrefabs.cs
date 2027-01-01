using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScpModdedRole;

/// <summary>
/// The prefabs given by the mods, and the templates copied from them.
/// </summary>
internal static class RolePrefabs
{
    private static readonly Dictionary<string, GameObject> PrefabByName = new(StringComparer.OrdinalIgnoreCase);

    private static GameObject _holder;

    public static void Register(string name, GameObject prefab)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A resource needs a name.");
        // Not ThrowIfNull: Unity also calls null a destroyed prefab.
        if (prefab == null) throw new ArgumentNullException(nameof(prefab));
        PrefabByName[name] = prefab;
    }

    public static bool TryGet(string name, out GameObject prefab) => PrefabByName.TryGetValue(name, out prefab);

    /// <summary>
    /// Copies a prefab under an inactive parent, so that the copy's Awake never runs.
    /// </summary>
    public static GameObject Copy(GameObject source, string roleId)
    {
        if (_holder == null)
        {
            _holder = new GameObject("ScpModdedRole");
            _holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_holder);
        }

        GameObject copy = UnityEngine.Object.Instantiate(source, _holder.transform, false);
        copy.name = $"ModdedRole_{roleId}";
        return copy;
    }
}
