using UnityEngine;

public sealed class ReboteFlight
{
    public const float StepSeconds = 1f / 180f;
    public const float Radius = .018f;
    public const float SpringRadius = .073f;
    public const float BellRadius = .065f;
    const float SpringSpeed = 2.65f;
    static readonly Vector3 Gravity = Vector3.down * 9.81f;

    public struct Spring
    {
        public Vector3 Center;
        public float Angle;
        public Vector3 Normal => Quaternion.AngleAxis(-Angle, Vector3.forward) * Vector3.up;
    }

    public sealed class Course
    {
        public ReboteRoom.Support Support;
        public Vector3 Start, Bell;
        public Vector3 Launch;
        public Spring Solution;
    }

    readonly Course course;
    readonly Spring spring;
    Vector3 velocity;
    float elapsed;
    readonly RaycastHit[] obstacles = new RaycastHit[16];
    public Vector3 Position { get; private set; }
    public int Notes { get; private set; }
    public bool Finished { get; private set; }
    public bool Won => Notes == 3;

    public ReboteFlight(Course course, Spring spring)
    {
        this.course = course;
        this.spring = spring;
        Position = course.Start;
        velocity = course.Launch;
    }

    public void Step()
    {
        if (Finished) return;
        elapsed += StepSeconds;
        var next = Position + velocity * StepSeconds + Gravity * (.5f * StepSeconds * StepSeconds);
        velocity += Gravity * StepSeconds;

        float first = 2;
        int instrument = -1;
        Vector3 impact = next;
        Check(Vector3.zero, Vector3.up, 0, 0);
        Check(spring.Center, spring.Normal, SpringRadius, 1);
        Check(course.Bell, Vector3.up, BellRadius, 2);
        var startWorld = course.Support.World(Position);
        var travel = course.Support.World(impact) - startWorld;
        if (travel.sqrMagnitude > .00000001f)
        {
            int hits = Physics.SphereCastNonAlloc(startWorld, Radius, travel.normalized, obstacles,
                travel.magnitude, 1 << ReboteRoom.FurnitureLayer, QueryTriggerInteraction.Ignore);
            float distance = float.PositiveInfinity;
            for (int i = 0; i < hits; i++)
                if (obstacles[i].collider != course.Support.Body)
                    distance = Mathf.Min(distance, obstacles[i].distance);
            if (distance < float.PositiveInfinity)
            {
                Position = course.Support.Local(startWorld + travel.normalized * distance);
                Finished = true;
                return;
            }
        }
        Position = impact;

        if (instrument >= 0)
        {
            if (instrument != Notes) { Finished = true; return; }
            Notes++;
            if (Notes == 3) { Finished = true; return; }
            if (instrument == 0)
                velocity.y = -velocity.y * .64f;
            else
                velocity = spring.Normal * SpringSpeed;
            Position += (instrument == 0 ? Vector3.up : spring.Normal) * .0005f;
        }
        Finished = elapsed >= 8 || Position.y < -.30f ||
            Mathf.Abs(Position.x) > course.Support.Length / 2 + .25f ||
            Mathf.Abs(Position.z) > course.Support.Width / 2 + .25f;

        void Check(Vector3 center, Vector3 normal, float radius, int index)
        {
            float before = Vector3.Dot(Position - center, normal) - Radius;
            float after = Vector3.Dot(next - center, normal) - Radius;
            if (before < 0 || after >= 0) return;
            float fraction = before / (before - after);
            if (fraction >= first) return;
            var ball = Vector3.LerpUnclamped(Position, next, fraction);
            var contact = ball - normal * Radius;
            bool inside = index == 0 ? course.Support.Contains(contact, 0) :
                (contact - center).sqrMagnitude <= radius * radius;
            if (!inside) return;
            first = fraction;
            impact = ball;
            instrument = index;
        }
    }

    public static Course FindCourse(ReboteRoom.Support support)
    {
        float span = Mathf.Min(support.Length, 1.50f);
        foreach (float direction in new[] { 1f, -1f })
        foreach (float destination in new[] { .31f, .25f, .19f })
        foreach (float strip in new[] { 0f, -.085f, .085f })
        {
            var course = new Course
            {
                Support = support,
                Start = new Vector3(-span * .32f * direction, .36f, strip),
                Launch = new Vector3(span * .61f * direction, 0, 0),
                Bell = new Vector3(span * destination * direction, .053f, strip)
            };
            bool supported = true;
            int samples = Mathf.CeilToInt(Mathf.Abs(course.Start.x - course.Bell.x) / .02f);
            for (int i = 0; i <= samples; i++)
                supported &= support.Contains(Vector3.Lerp(course.Start, course.Bell, i / (float)samples), .10f);
            if (!supported) continue;

            float apexX = -.026f * span * direction;
            foreach (float offset in new[] { 0f, -.04f, .04f, -.08f, .08f })
            for (int attempt = 0; attempt < 61; attempt++)
            {
                int delta = (attempt + 1) / 2 * (attempt % 2 == 0 ? 1 : -1);
                int angle = Mathf.RoundToInt(span * 12.5f) + delta;
                if (angle < 0 || angle > 65) continue;
                course.Solution = new Spring { Center = new Vector3(apexX + offset * span, .082f, strip),
                    Angle = angle * direction };
                var trial = new ReboteFlight(course, course.Solution);
                while (!trial.Finished) trial.Step();
                if (trial.Won) return course;
            }
        }
        return null;
    }
}
