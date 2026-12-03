using System.Collections.Generic;

static class SafeDict
{
    public static TV GetValue<TK, TV>(
        this IDictionary<TK, TV> dict,
        TK key,
        TV defaultValue = default(TV)
    )
    {
        // dict is null when its cache file couldn't be read.
        if (dict is null || key is null)
            return defaultValue;
        return dict.TryGetValue(key, out var value) ? value : defaultValue;
    }
}
