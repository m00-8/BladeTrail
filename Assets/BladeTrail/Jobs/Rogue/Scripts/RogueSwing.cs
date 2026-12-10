using UnityEngine;

namespace BladeTrail
{
    // A stroke is measured in rig space. Moving or rotating the XR origin while the
    // controller is still cannot draw a blade segment through the world.
    internal sealed class RogueSwing
    {
        internal enum Phase { Idle, Start, Travel }
        internal struct Blade
        {
            internal Vector3 grip, tip;
            internal Blade(Vector3 grip, Vector3 tip) { this.grip = grip; this.tip = tip; }
            internal Blade InWorld(Pose origin) => new Blade(origin.position + origin.rotation * grip,
                origin.position + origin.rotation * tip);
            internal Blade Transformed(Matrix4x4 matrix) =>
                new Blade(matrix.MultiplyPoint3x4(grip), matrix.MultiplyPoint3x4(tip));
        }

        internal Blade From, To;
        Blade previous, beginning;
        Vector3 direction,previousHead,beginningHead;
        float idleTime, lastTime, beganAt;
        bool seeded, moving, qualified;
        Collider[] overlaps = new Collider[16];

        internal void Reset() { seeded = moving = qualified = false; }

        internal Phase Sample(JobFrame frame, Vector3 tipInGrip, float distance, float speed)
        {
            var inverse = Quaternion.Inverse(frame.TrackingOrigin.rotation);
            var grip = inverse * (frame.Palm.position - frame.TrackingOrigin.position);
            var tip = grip + inverse * (frame.Palm.rotation * frame.EquipmentRotation * tipInGrip);
            var current = new Blade(grip, tip);
            var head = inverse * (frame.Head.position - frame.TrackingOrigin.position);
            var headStep = head - previousHead;
            previousHead = head;
            var tipStep = tip - previous.tip;
            var handStep = grip - previous.grip;
            var step = tipStep.sqrMagnitude >= handStep.sqrMagnitude ? tipStep : handStep;
            float dt = frame.Time - lastTime;
            lastTime = frame.Time;
            var prior = previous;
            previous = current;

            if (!seeded || dt <= 0 || dt > .12f || step.magnitude > .8f)
            {
                seeded = true; moving = qualified = false;
                return Phase.Idle;
            }
            // A room-scale step moves head and hand together. Require both controller
            // travel and arm travel, so head movement alone cannot initiate a cut either.
            var relativeTip = tipStep - headStep;
            var relativeHand = handStep - headStep;
            var armStep = relativeTip.sqrMagnitude >= relativeHand.sqrMagnitude ? relativeTip : relativeHand;
            float travel = Mathf.Min(step.magnitude, armStep.magnitude);
            if (travel < speed * .45f * dt)
            {
                idleTime += dt;
                if (idleTime >= .055f) moving = qualified = false;
                return Phase.Idle;
            }
            idleTime = 0;
            Vector3 heading = armStep.normalized;
            if (!moving || Vector3.Dot(heading, direction) < -.45f)
            {
                moving = true; qualified = false;
                beginning = prior; beginningHead = head - headStep; beganAt = frame.Time - dt;
            }
            direction = heading;
            From = prior.InWorld(frame.TrackingOrigin);
            To = current.InWorld(frame.TrackingOrigin);
            if (qualified) return Phase.Travel;

            float net = Mathf.Max((grip - beginning.grip).magnitude, (tip - beginning.tip).magnitude);
            Vector3 bodyTravel = head - beginningHead;
            float armNet = Mathf.Max((grip - beginning.grip - bodyTravel).magnitude,
                (tip - beginning.tip - bodyTravel).magnitude);
            if (Mathf.Min(net, armNet) < distance || Mathf.Min(net, armNet) < speed * (frame.Time - beganAt))
            {
                // A slow wind-up should not dilute the speed of the following cut.
                if (travel < speed * dt) { beginning = current; beginningHead = head; beganAt = frame.Time; }
                return Phase.Idle;
            }
            From = beginning.InWorld(frame.TrackingOrigin);
            qualified = true;
            return Phase.Start;
        }

        internal ICombatTarget Contact(float radius, out Vector3 point)
        {
            // Sweep the usable edge from heel to tip, including between low-rate XR samples.
            Vector3 oldEdge = From.tip - From.grip, newEdge = To.tip - To.grip;
            float angle = Vector3.Angle(oldEdge, newEdge) * Mathf.Deg2Rad;
            float travel = Vector3.Distance(From.grip, To.grip) + angle * oldEdge.magnitude;
            int samples = Mathf.Max(1, Mathf.CeilToInt(travel / radius));
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                Vector3 grip = Vector3.Lerp(From.grip, To.grip, t);
                Vector3 end = grip + Vector3.Slerp(oldEdge, newEdge, t);
                Vector3 heel = Vector3.Lerp(grip, end, .23f);
                int count;
                while ((count = Physics.OverlapCapsuleNonAlloc(heel, end, radius, overlaps,
                        Physics.AllLayers, QueryTriggerInteraction.Collide)) == overlaps.Length)
                    System.Array.Resize(ref overlaps, overlaps.Length * 2);

                ICombatTarget first = null;
                float nearest = float.PositiveInfinity;
                point = default;
                for (int j = 0; j < count; j++)
                {
                    var volume = overlaps[j];
                    overlaps[j] = null;
                    var receiver = volume.GetComponentInParent<ICombatTarget>();
                    if (receiver == null || !receiver.Vulnerable) continue;
                    // Start outside even if the blade tip is already inside a large body.
                    var bounds = volume.bounds;
                    Vector3 edge = end - heel;
                    float fraction = Mathf.Clamp01(Vector3.Dot(bounds.center - heel, edge) /
                        Mathf.Max(.00001f, edge.sqrMagnitude));
                    var along = heel + edge * fraction;
                    var surface = volume.ClosestPoint(along);
                    if ((surface - along).sqrMagnitude < .0000001f)
                    {
                        var approach = Vector3.Lerp(To.grip - From.grip, To.tip - From.tip, fraction).normalized;
                        if (approach.sqrMagnitude < .5f) approach = Vector3.up;
                        float span = 2 * bounds.extents.magnitude + radius;
                        if (volume.Raycast(new Ray(along - approach * span, approach), out var hit, span + radius))
                            surface = hit.point;
                    }
                    float proximity = (surface-end).sqrMagnitude;
                    if (proximity >= nearest) continue;
                    first = receiver; nearest = proximity; point = surface;
                }
                if (first != null) return first;
            }
            point = default;
            return null;
        }
    }
}
