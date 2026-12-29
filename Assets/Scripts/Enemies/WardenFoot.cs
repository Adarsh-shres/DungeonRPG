using UnityEngine;

// Preserve the authored heel roll and toe-off. Only correct the residual ground error.
internal sealed class WardenFoot
{
    private readonly Transform thigh, knee, ankle;
    private readonly Quaternion inverseBind;
    private readonly float upper, lower, scale;
    private Vector3 planted;
    private bool locked;

    public WardenFoot(Transform hips, string side)
    {
        thigh = hips.Find("Thigh." + side);
        knee = thigh.Find("Shin." + side);
        ankle = knee.Find("Foot." + side);
        upper = Vector3.Distance(thigh.position, knee.position);
        lower = Vector3.Distance(knee.position, ankle.position);
        scale = ankle.lossyScale.y / 1.09f;
        inverseBind = Quaternion.Inverse(ankle.rotation) * hips.rotation;
    }

    public void Release() => locked = false;

    public void Ground(Transform root, LayerMask layers)
    {
        Quaternion rotation = ankle.rotation;
        Quaternion sole = rotation * inverseBind;
        Vector3 heel = sole * new Vector3(0, -.1175f, -.059f) * scale;
        Vector3 toe = sole * new Vector3(0, -.1175f, .213f) * scale;
        Vector3 support = heel.y < toe.y ? heel : toe;
        Vector3 contact = ankle.position + support;
        if (!Physics.Raycast(contact + Vector3.up * .23f, Vector3.down, out var ground,
                .52f, layers, QueryTriggerInteraction.Ignore))
        {
            Release();
            return;
        }

        // The baked floor in SampleScene lies 4 cm below the NavMesh.
        float lift = Mathf.Max(0, contact.y - root.position.y + .04f);
        if (lift > .025f || Mathf.Abs(heel.y - toe.y) > .035f ||
            (ankle.position - planted).sqrMagnitude > .0144f) Release();
        Vector3 goal = ankle.position;
        if (locked)
        {
            goal.x = planted.x;
            goal.z = planted.z;
        }
        else if (lift < .008f && Mathf.Abs(heel.y - toe.y) < .015f)
        {
            planted = goal;
            locked = true;
        }

        goal.y = ground.point.y - support.y + lift;
        if ((goal - ankle.position).sqrMagnitude < .000001f) return;
        Vector3 delta = goal - thigh.position;
        float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(upper - lower) + .001f, upper + lower - .0001f);
        Vector3 axis = delta.normalized;
        Vector3 pole = Vector3.ProjectOnPlane(knee.position - thigh.position, axis);
        if (pole.sqrMagnitude < .00001f) pole = Vector3.ProjectOnPlane(root.forward, axis);
        float along = (upper * upper - lower * lower + distance * distance) / (2 * distance);
        float outwards = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
        Vector3 bend = axis * along + pole.normalized * outwards;
        thigh.rotation = Quaternion.FromToRotation(knee.position - thigh.position, bend) * thigh.rotation;
        knee.rotation = Quaternion.FromToRotation(ankle.position - knee.position,
            thigh.position + axis * distance - knee.position) * knee.rotation;
        ankle.rotation = rotation;
    }
}
