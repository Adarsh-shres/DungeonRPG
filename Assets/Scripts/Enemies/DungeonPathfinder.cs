using System.Collections.Generic;
using UnityEngine;

// Single-floor navigation. Physics supplies geometry only; search, smoothing and
// movement are ours. The grid starts at the guard's feet on each new query.
public sealed class DungeonPathfinder
{
    const float Cell = .4f, Radius = .5f, Height = 1.98f;
    const int Budget = 2048;
    readonly Transform body;
    readonly Collider[] overlaps = new Collider[32];
    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly List<Vector3> route = new();
    readonly Dictionary<Vector2Int, int> costs = new();
    readonly Dictionary<Vector2Int, Vector2Int> parent = new();
    readonly Dictionary<Vector2Int, bool> walkable = new();
    readonly List<(Vector2Int cell, int g, int f)> heap = new();
    Vector3 origin;
    Transform target;
    int index;
    float speed, stop;

    public DungeonPathfinder(Transform body) => this.body = body;
    public Vector3 Velocity { get; private set; }
    public bool Moving => index < route.Count;
    public Vector3 Direction => Moving ? route[index] - body.position : Vector3.zero;

    bool Obstacle(Collider c) => !c.transform.IsChildOf(body) &&
        (!target || !c.transform.IsChildOf(target));

    // Preserve the root's authored floor offset for the Warden's foot IK.
    bool Floor(Vector3 p)
    {
        int n = Physics.RaycastNonAlloc(p + Vector3.up * .12f, Vector3.down, hits,
            .28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (Obstacle(hits[i].collider) && hits[i].normal.y > .95f) return true;
        return false;
    }

    static Vector3 Bottom(Vector3 p) => p + Vector3.up * (Radius + .03f);
    static Vector3 Top(Vector3 p) => p + Vector3.up * (Height - Radius);

    bool Free(Vector3 p)
    {
        if (!Floor(p)) return false;
        int n = Physics.OverlapCapsuleNonAlloc(Bottom(p), Top(p), Radius, overlaps,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (n == overlaps.Length) return false;
        for (int i = 0; i < n; i++) if (Obstacle(overlaps[i])) return false;
        return true;
    }

    bool Clear(Vector3 a, Vector3 b)
    {
        float length = Vector3.Distance(a, b);
        if (length < .0001f) return true;
        Vector3 dir = (b - a) / length;
        int n = Physics.CapsuleCastNonAlloc(Bottom(a), Top(a), Radius, dir, hits,
            length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (n == hits.Length) return false;
        for (int i = 0; i < n; i++) if (Obstacle(hits[i].collider)) return false;
        for (float d = Cell / 2; d < length; d += Cell / 2)
            if (!Floor(a + dir * d)) return false;
        return true;
    }

    Vector3 World(Vector2Int c) => origin + new Vector3(c.x * Cell, 0, c.y * Cell);
    bool Open(Vector2Int c)
    {
        if (!walkable.TryGetValue(c, out bool ok)) walkable[c] = ok = Free(World(c));
        return ok;
    }

    // Octile distance: a straight move costs 10, a diagonal costs 14.
    static int Estimate(Vector2Int delta)
    {
        int x = Mathf.Abs(delta.x), y = Mathf.Abs(delta.y);
        return 10 * Mathf.Max(x, y) + 4 * Mathf.Min(x, y);
    }

    void Push(Vector2Int c, int g, Vector2Int goal)
    {
        int f = g + Estimate(goal - c);
        int i = heap.Count;
        heap.Add(default);
        while (i > 0 && heap[(i - 1) / 2].f > f)
        {
            heap[i] = heap[(i - 1) / 2];
            i = (i - 1) / 2;
        }
        heap[i] = (c, g, f);
    }

    (Vector2Int cell, int g, int f) Pop()
    {
        var best = heap[0];
        var last = heap[heap.Count - 1];
        heap.RemoveAt(heap.Count - 1);
        int i = 0;
        while (2 * i + 1 < heap.Count)
        {
            int child = 2 * i + 1;
            if (child + 1 < heap.Count && heap[child + 1].f < heap[child].f) child++;
            if (heap[child].f >= last.f) break;
            heap[i] = heap[child];
            i = child;
        }
        if (heap.Count > 0) heap[i] = last;
        return best;
    }

    public bool Plan(Vector3 goal, Transform player, float sampleRadius, float stoppingDistance, bool directOnly = false)
    {
        route.Clear();
        index = 0;
        origin = body.position;
        target = player;
        stop = stoppingDistance;
        if (Mathf.Abs(goal.y - origin.y) > sampleRadius || !Free(origin)) return false;
        goal.y = origin.y;
        bool exact = Free(goal);
        if (exact && Clear(origin, goal))
        {
            route.Add(goal);
            return true;
        }
        if (directOnly) return false;

        var delta = (goal - origin) / Cell;
        var end = new Vector2Int(Mathf.RoundToInt(delta.x), Mathf.RoundToInt(delta.z));
        walkable.Clear();
        costs.Clear();
        parent.Clear();
        heap.Clear();
        costs[Vector2Int.zero] = 0;
        Push(Vector2Int.zero, 0, end);
        int expanded = 0;
        while (heap.Count > 0 && expanded < Budget)
        {
            var (c, g, _) = Pop();
            if (g != costs[c]) continue; // Superseded queue entry.
            expanded++;
            var p = World(c);
            float distance = Vector3.Distance(p, goal);
            if (exact ? distance <= Cell && Clear(p, goal) : distance <= Mathf.Min(sampleRadius, Cell * 1.5f))
            {
                if (exact) route.Add(goal);
                else stop = Mathf.Max(0, stop - distance);
                while (c != Vector2Int.zero)
                {
                    route.Add(World(c));
                    c = parent[c];
                }
                route.Reverse();
                // Skip redundant corners only when the entire capsule fits.
                while (index + 1 < route.Count && Clear(origin, route[index + 1])) index++;
                return Moving;
            }
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0) continue;
                bool diagonal = x != 0 && y != 0;
                var next = c + new Vector2Int(x, y);
                int cost = g + (diagonal ? 14 : 10);
                if (costs.TryGetValue(next, out int old) && old <= cost) continue;
                if (!Open(next)) continue;
                if (diagonal && (!Open(c + new Vector2Int(x, 0)) || !Open(c + new Vector2Int(0, y)))) continue;
                if (!Clear(p, World(next))) continue;
                costs[next] = cost;
                parent[next] = c;
                Push(next, cost, end);
            }
        }
        return false;
    }

    public void Stop()
    {
        route.Clear();
        index = 0;
        speed = 0;
        Velocity = Vector3.zero;
    }

    public void Tick(float maxSpeed, float dt)
    {
        if (!Moving || dt <= 0) { Stop(); return; }
        Vector3 p = body.position;
        while (index + 1 < route.Count && Free(route[index + 1]) && Clear(p, route[index + 1])) index++;
        float left = Direction.magnitude - stop;
        for (int i = index + 1; i < route.Count; i++)
            left += Vector3.Distance(route[i - 1], route[i]);
        if (left <= .001f) { Stop(); return; }
        speed = Mathf.MoveTowards(speed, maxSpeed, 12f * dt);
        Vector3 next = Vector3.MoveTowards(p, route[index], Mathf.Min(left, speed * dt));
        if (!Free(next) || !Clear(p, next)) { Stop(); return; }
        body.position = next;
        Velocity = (next - p) / dt;
        if (next == route[index]) index++;
    }
}
