using System;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>Montículo binario: da siempre el valor de menor clave (PriorityQueue de .NET no está disponible en Unity).</summary>
    public sealed class MinHeap
    {
        private float[] keys;
        private int[] values;

        public int Count { get; private set; }

        public MinHeap(int capacity)
        {
            keys = new float[Mathf.Max(16, capacity)];
            values = new int[keys.Length];
        }

        public void Push(float key, int value)
        {
            if (Count == keys.Length)
            {
                Array.Resize(ref keys, keys.Length * 2);
                Array.Resize(ref values, values.Length * 2);
            }

            int i = Count++;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (keys[parent] <= key) break;
                keys[i] = keys[parent];
                values[i] = values[parent];
                i = parent;
            }
            keys[i] = key;
            values[i] = value;
        }

        public void Pop(out float key, out int value)
        {
            key = keys[0];
            value = values[0];
            float lastKey = keys[--Count];
            int lastValue = values[Count];

            int i = 0;
            while (true)
            {
                int child = i * 2 + 1;
                if (child >= Count) break;
                if (child + 1 < Count && keys[child + 1] < keys[child]) child++;
                if (keys[child] >= lastKey) break;
                keys[i] = keys[child];
                values[i] = values[child];
                i = child;
            }
            keys[i] = lastKey;
            values[i] = lastValue;
        }
    }
}
