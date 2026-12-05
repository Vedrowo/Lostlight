using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// A copy of a component's own fields, taken at the start of the first episode and written back on each reset
// (stage 5b). It covers the many small private fields of the player scripts (timers, smoothing, flags), so a
// field added later is reset without anyone remembering to.
//
// Copied: value types, strings, and references to Unity objects and delegates (put back as they were).
// A field holding any other object (a list, a plain class) would only have its reference put back, not its
// contents, so it must be reset by the component itself and named in `handledByOwner`; any other such field is
// reported as an error when the snapshot is taken.
public sealed class EpisodeSnapshot
{
    readonly List<(FieldInfo field, object value)> values = new List<(FieldInfo, object)>();

    public static EpisodeSnapshot Take(object target, params string[] handledByOwner)
    {
        var snapshot = new EpisodeSnapshot();
        var skip = new HashSet<string>(handledByOwner);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        for (Type t = target.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
        {
            foreach (var f in t.GetFields(flags))
            {
                if (f.IsInitOnly || f.IsLiteral || skip.Contains(f.Name)) continue;
                Type ft = f.FieldType;
                bool copyable = ft.IsValueType || ft == typeof(string) || ft.IsEnum
                                || typeof(UnityEngine.Object).IsAssignableFrom(ft)
                                || typeof(Delegate).IsAssignableFrom(ft)
                                || (ft.IsArray && typeof(UnityEngine.Object).IsAssignableFrom(ft.GetElementType()));
                if (!copyable)
                {
                    Debug.LogError($"[EpisodeSnapshot] {t.Name}.{f.Name} ({ft.Name}) holds an object whose contents a snapshot cannot restore; reset it in ResetForEpisode and list it as handled.");
                    continue;
                }
                snapshot.values.Add((f, f.GetValue(target)));
            }
        }
        return snapshot;
    }

    public void Restore(object target)
    {
        foreach (var (field, value) in values) field.SetValue(target, value);
    }

    public int FieldCount => values.Count;
}
