using System.Collections.Generic;
using Verse;

namespace RimDpsAnalysis;

// Merge rows in distance order. Only the next cell in each direction needs
// queuing, so even a whole-map scan starts with just one cell.
internal sealed class DpsRadialScan
{
    private readonly PriorityQueue<IntVec3, long> pending = new();
    private IntVec3 center;
    private IntVec3 size;

    public void Clear() => pending.Clear();

    public void Reset(IntVec3 origin, IntVec3 mapSize)
    {
        pending.Clear();
        center = origin;
        size = mapSize;
        pending.Enqueue(center, 0);
    }

    // Leave the next ring queued when a finite radius is reached. Expanding
    // the radius can then resume without walking the completed disk again.
    public bool TryPeek(int radius, out IntVec3 cell) =>
        pending.TryPeek(out cell, out var distance) && distance <= (long)radius * radius;

    public void Advance()
    {
        var cell = pending.Dequeue();
        if (cell.x == center.x)
        {
            // Only the midpoint of a row opens the next row above or below.
            if (cell.z <= center.z) Add(cell.x, cell.z - 1);
            if (cell.z >= center.z) Add(cell.x, cell.z + 1);
        }
        if (cell.x <= center.x) Add(cell.x - 1, cell.z);
        if (cell.x >= center.x) Add(cell.x + 1, cell.z);
    }

    private void Add(int x, int z)
    {
        if (x < 0 || x >= size.x || z < 0 || z >= size.z) return;
        long dx = x - center.x;
        long dz = z - center.z;
        pending.Enqueue(new IntVec3(x, 0, z), dx * dx + dz * dz);
    }
}
