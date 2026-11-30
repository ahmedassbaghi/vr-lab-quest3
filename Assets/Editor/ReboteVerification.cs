using System;
using UnityEngine;

public static class ReboteVerification
{
    public static void Run()
    {
        Verify(.60f, .40f, .69f, 32);
        Verify(.70f, .48f, .99f, 24);
        Verify(1.35f, .62f, .82f, -12);
        Verify(2.10f, .80f, 1.10f, 90);
        Debug.Log("REBOTE_VERIFICATION_OK");
    }

    static void Verify(float length, float width, float height, float rotation)
    {
        var support = new ReboteRoom.Support
        {
            Length = length,
            Width = width,
            Surface = new Pose(new Vector3(0, height, 2), Quaternion.Euler(0, rotation, 0)),
            Simulated = true
        };
        var course = ReboteFlight.FindCourse(support);
        Require(course != null, $"El soporte {length:F2} × {width:F2} debe tener una solución.");
        var view = new ReboteFlight(course, course.Solution);
        while (view.Notes == 0 && !view.Finished) view.Step();
        Require(view.Notes == 1, "El tablero debe producir la primera nota.");
        Require(Mathf.Abs(support.World(view.Position).y - height - ReboteFlight.Radius) < .001f,
            "El contacto debe corresponder a la altura del soporte.");

        var missed = course.Solution;
        missed.Center.y = .36f;
        missed.Angle = -45;
        VerifyTiming(course, course.Solution, true);
        VerifyTiming(course, missed, false);
        Debug.Log($"REBOTE_CASE length={length:F2} width={width:F2} top={height:F2} yaw={rotation:F0}");
    }

    static void VerifyTiming(ReboteFlight.Course course, ReboteFlight.Spring spring, bool expectWin)
    {
        var normal = Simulate(course, spring, 1);
        var slow = Simulate(course, spring, .5f);
        Require(normal.flight.Won == expectWin && slow.flight.Won == expectWin, "Resultado incorrecto.");
        Require(normal.flight.Notes == slow.flight.Notes &&
            Vector3.Distance(normal.flight.Position, slow.flight.Position) < .00001f,
            "El ensayo lento debe seguir la misma trayectoria.");
        Require(Mathf.Abs(slow.frames - 2 * normal.frames) <= 1, "El ensayo lento debe durar el doble.");
    }

    static (ReboteFlight flight, int frames) Simulate(ReboteFlight.Course course, ReboteFlight.Spring spring, float rate)
    {
        var flight = new ReboteFlight(course, spring);
        int frames = 0;
        float accumulator = 0;
        while (!flight.Finished && frames < 1000)
        {
            frames++;
            accumulator += rate / 60;
            while (accumulator >= ReboteFlight.StepSeconds && !flight.Finished)
            {
                accumulator -= ReboteFlight.StepSeconds;
                flight.Step();
            }
        }
        Require(flight.Finished, "El ensayo excedió el tiempo máximo.");
        return (flight, frames);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
