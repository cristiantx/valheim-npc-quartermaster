using System;
using System.Collections.Generic;
namespace ValheimNpcCompanions
{
    // Allocate per synchronous scan only: never cache inventory, access or ownership.
    public sealed class ScanMemo<TKey, TValue>
    {
        private readonly Dictionary<TKey, TValue> values = new Dictionary<TKey, TValue>();
        public TValue Get(TKey key, Func<TValue> calculate)
        {
            TValue value;
            if (!values.TryGetValue(key, out value)) { value = calculate(); values.Add(key, value); }
            return value;
        }
    }
}
