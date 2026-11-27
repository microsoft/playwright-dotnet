/*
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System.Collections.Generic;
using System.Linq;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/isomorphic/multimap.ts.</summary>
internal class MultiMap<TKey, TValue>
    where TKey : notnull
{
    private readonly Dictionary<TKey, List<TValue>> _map;

    internal MultiMap()
    {
        _map = new Dictionary<TKey, List<TValue>>();
    }

    internal void Set(TKey key, TValue value)
    {
        if (!_map.TryGetValue(key, out var values))
        {
            values = new List<TValue>();
            _map[key] = values;
        }
        values.Add(value);
    }

    internal List<TValue> Get(TKey key)
    {
        return _map.TryGetValue(key, out var values) ? values : new List<TValue>();
    }

    internal bool Has(TKey key)
    {
        return _map.ContainsKey(key);
    }

    internal void Delete(TKey key, TValue value)
    {
        if (!_map.TryGetValue(key, out var values))
        {
            return;
        }
        if (values.Contains(value))
        {
            _map[key] = values.Where(v => !EqualityComparer<TValue>.Default.Equals(value, v)).ToList();
        }
    }

    internal void DeleteAll(TKey key)
    {
        _map.Remove(key);
    }

    internal bool HasValue(TKey key, TValue value)
    {
        if (!_map.TryGetValue(key, out var values))
        {
            return false;
        }
        return values.Contains(value);
    }

    internal int Size => _map.Count;

    internal Dictionary<TKey, List<TValue>>.Enumerator GetEnumerator()
    {
        return _map.GetEnumerator();
    }

    internal Dictionary<TKey, List<TValue>>.KeyCollection Keys()
    {
        return _map.Keys;
    }

    internal List<TValue> Values()
    {
        var result = new List<TValue>();
        foreach (var key in Keys())
        {
            result.AddRange(Get(key));
        }
        return result;
    }

    internal void Clear()
    {
        _map.Clear();
    }
}
