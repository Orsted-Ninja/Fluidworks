using System;
using UnityEngine;
using UnityEngine.Rendering;

// Each request is consumed in its own completion callback. The previous complete
// snapshot remains readable while the next three fields are in flight.
public sealed class GridDiagnosticsReadback
{
    public Vector3[] Velocity { get; private set; }
    public float[] Pressure { get; private set; }
    public float[] Divergence { get; private set; }
    public bool Pending => remaining != 0;

    Vector3[] velocity;
    float[] pressure, divergence;
    int remaining;
    bool failed;
    float pressureScale;
    Action completed;
    readonly Action<AsyncGPUReadbackRequest> onVelocity, onPressure, onDivergence;

    public GridDiagnosticsReadback()
    {
        onVelocity = request => Receive(request, velocity);
        onPressure = request => Receive(request, pressure);
        onDivergence = request => Receive(request, divergence);
    }

    // Retire this instance when the domain changes. Outstanding callbacks can
    // finish without touching the replacement grid or its owner.
    public void Cancel() => completed = null;

    public void Request(ComputeBuffer v, ComputeBuffer p, ComputeBuffer d,
                        float density, float dt, Action publish)
    {
        if (Pending) return;
        if (velocity == null || velocity.Length != v.count)
        {
            velocity = new Vector3[v.count];
            pressure = new float[v.count];
            divergence = new float[v.count];
        }

        // Projection subtracts grad(phi) from velocity, so phi = dt * p / rho.
        pressureScale = density / dt;
        completed = publish;
        failed = false;
        remaining = 3;
        AsyncGPUReadback.Request(v, onVelocity);
        AsyncGPUReadback.Request(p, onPressure);
        AsyncGPUReadback.Request(d, onDivergence);
    }

    void Receive<T>(AsyncGPUReadbackRequest request, T[] target) where T : struct
    {
        if (request.hasError) failed = true;
        if (!failed && completed != null)
        {
            var data = request.GetData<T>();
            if (data.Length != target.Length) failed = true;
            else data.CopyTo(target);
        }
        if (--remaining != 0 || completed == null) return;
        var publish = completed;
        completed = null;
        if (failed) return;

        for (int i = 0; i < pressure.Length; i++) pressure[i] *= pressureScale;
        (Velocity, velocity) = (velocity, Velocity);
        (Pressure, pressure) = (pressure, Pressure);
        (Divergence, divergence) = (divergence, Divergence);
        publish();
    }
}
