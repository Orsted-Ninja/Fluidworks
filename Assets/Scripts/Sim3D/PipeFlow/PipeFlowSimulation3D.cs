using UnityEngine;
using AeroFlow.Core;
using System.Collections.Generic;
using System;
using UnityEngine.Rendering;
using AeroFlow.Visualization;

namespace AeroFlow.Sim3D.PipeFlow
{
    [System.Serializable]
    public class PipeFlowSettings
    {
        public string visualizationMode = PipeFlowSimulation3D.VisualizationStreamlines;
        public float inletVelocity = 2f;
        public float fluidDensity = 998f;         // water by default
        public float dynamicViscosity = 1.003e-3f; // water at 20°C
        public float turbulenceIntensity = 1.0f;
        public float timeScale = 1.0f;
        public int iterationsPerFrame = 4;
    }

    [System.Serializable]
    public struct OpeningInfo
    {
        public int id;
        public Vector3 position;   // world-space centroid
        public Vector3 normal;     // outward normal
        public float radius;       // approximate radius
        public int cellCount;      // how many grid cells in this opening
    }

    [System.Serializable]
    public struct PipeFlowDiagnostics
    {
        public bool valid;
        public float meanVelocity;
        public float maxVelocity;
        public float pressureDrop;
        public float wallShear;
        public float divergenceL1;
        public float flowRate;
        public float outletFlowRate;
        public float portSpacing, leakFlowRate;
        public string portSummary, portCsv;
        public string stability;
        public int fluidCellCount;
        public int openingCount;
        public float pipeReynolds;
    }

    public class PipeFlowSimulation3D : MonoBehaviour
    {
        public const string VisualizationStreamlines = "Streamlines";
        public const string VisualizationSurfacePressure = "Surface Pressure";
        public const string VisualizationSurfaceFriction = "Surface Friction";

        public PipeFlowSettings settings = new PipeFlowSettings();
        public BoundaryConditionManager boundaryManager;
        public event Action OnSimulationCompleted;

        [Header("Grid Resolution")]
        [Range(16, 128)] public int gridSizeX = 64;
        [Range(8, 96)]  public int gridSizeY = 32;
        [Range(8, 96)]  public int gridSizeZ = 32;

        [Header("Solver Quality")]
        [Range(1, 12)] public int diffusionIterations = 3;
        [Range(4, 80)] public int pressureIterations = 24;
        [Range(0f, 0.05f)] public float velocityDamping = 0f;
        [Range(0f, 3f)]    public float vorticityConfinement = 0f;

        [Header("Flow Alignment")]
        public WindTunnelFlowAxis flowAxis = WindTunnelFlowAxis.LocalX;

        bool isPaused = true;
        bool isInitialized;
        float currentStepTime = 1f / 60f;
        PipeFlowDiagnostics diagnostics;
        readonly FlowHistory history = new FlowHistory();

        // One entry per completed GPU readback. Screening thresholds are dimensionless.
        public sealed class FlowHistory
        {
            const int N = 8;
            readonly float[] drop = new float[N], error = new float[N], residual = new float[N];
            int samples;
            public void Clear() => samples = 0;

            public string Record(float inlet, float outlet, float pressure, float dynamicPressure, float divScale)
            {
                if (!(inlet > 1e-8f && dynamicPressure > 0f) || !float.IsFinite(inlet + outlet + pressure + dynamicPressure + divScale))
                {
                    Clear();
                    return "No usable flow sample";
                }
                int slot = samples++ % N;
                drop[slot] = pressure / dynamicPressure;
                error[slot] = Mathf.Abs(inlet - outlet) / inlet;
                residual[slot] = Mathf.Abs(divScale);
                if (samples < N) return $"Collecting flow history {samples}/{N}";
                float span = Mathf.Max(drop) - Mathf.Min(drop);
                float imbalance = Mathf.Max(error), divergence = Mathf.Max(residual);
                bool stable = imbalance <= 0.02f && span <= 0.02f && divergence <= 0.01f;
                return (stable ? "Stable window" : "Unsettled") +
                    $" ({N} samples)\nPeak imbalance {imbalance:P1}\nPressure span / q {span:G3}\nMean |div| D/U peak {divergence:G3}";
            }
        }
        int historyInputs;
        int InputsHash() => System.HashCode.Combine(settings.inletVelocity, settings.fluidDensity,
            settings.dynamicViscosity, settings.turbulenceIntensity, settings.timeScale,
            settings.iterationsPerFrame, pressureIterations, diffusionIterations);
        float nextDiagnosticsTime, lastStepSeconds;

        private string lastVisualizationMode = "";
        private float nextBoundaryCheckTime = 0f;

        ComputeShader pipeShader;
        ComputeBuffer gridVelocity, gridVelocityTmp;
        ComputeBuffer gridPressure, gridPressureTmp;
        ComputeBuffer gridDivergence;
        ComputeBuffer obstacleMaskBuffer;
        ComputeBuffer openingMaskBuffer;
        ComputeBuffer openingTypesBuffer; // 0=unassigned, 1=inlet, 2=outlet

        int applyForcesKernel, advectVelocityKernel, diffuseKernel, vorticityKernel;
        int divergenceKernel, jacobiKernel, projectKernel, advectParticlesKernel;
        Vector3Int initializedSize;
        Vector3Int GridSize => new Vector3Int(gridSizeX, gridSizeY, gridSizeZ);
        int[] obstacleMaskCache;
        int[] openingMaskCache;
        int obstacleMaskSignature;
        bool hasObstacleMaskSignature;
        Vector3 lastCellSize = Vector3.one;
        Vector3 lastBoundsCenter, lastBoundsSize;
        GridDiagnosticsReadback readback = new GridDiagnosticsReadback();
        Vector3[] diagnosticsVelocityCache => readback.Velocity;
        float[] diagnosticsPressureCache => readback.Pressure;
        float[] diagnosticsDivergenceCache => readback.Divergence;

        int cachedFluidCellCount;
        int cachedOpeningCount;
        List<OpeningInfo> detectedOpenings = new List<OpeningInfo>();

        public bool TryGetDiagnostics(out PipeFlowDiagnostics value)
        {
            value = diagnostics;
            return diagnostics.valid && historyInputs == InputsHash() && HasValidBoundaryAssignments();
        }

        public List<OpeningInfo> GetDetectedOpenings() => detectedOpenings;
        public int FluidCellCount => cachedFluidCellCount;
        public bool PipeMaskFailed => hasObstacleMaskSignature && cachedOpeningCount < 2;

        public bool IsPaused => isPaused;

        public bool HasValidBoundaryAssignments()
        {
            if (boundaryManager == null)
            {
                if (Time.time > nextBoundaryCheckTime)
                {
                    boundaryManager = FindAnyObjectByType<BoundaryConditionManager>();
                    nextBoundaryCheckTime = Time.time + 1f;
                }
            }
            return boundaryManager != null && boundaryManager.HasValidFlowAssignments();
        }

        public static string NormalizeVisualizationMode(string mode)
        {
            if (string.Equals(mode, VisualizationStreamlines, StringComparison.OrdinalIgnoreCase))
                return VisualizationStreamlines;
            if (string.Equals(mode, VisualizationSurfacePressure, StringComparison.OrdinalIgnoreCase))
                return VisualizationSurfacePressure;
            if (string.Equals(mode, VisualizationSurfaceFriction, StringComparison.OrdinalIgnoreCase))
                return VisualizationSurfaceFriction;
            return VisualizationStreamlines;
        }

        public void SetVisualizationMode(string mode)
        {
            settings.visualizationMode = NormalizeVisualizationMode(mode);
            ApplyVisualizationState();
        }

        public void Play()
        {
            InitializeIfNeeded();
            isPaused = false;
        }

        public void Pause() { isPaused = true; }

        public void InvalidateBoundaryState()
        {
            hasObstacleMaskSignature = false;
            cachedOpeningCount = cachedFluidCellCount = 0;
            detectedOpenings.Clear();
            InvalidateDiagnostics();
        }

        public void ResetForModelChange()
        {
            Pause();
            InvalidateBoundaryState();
            if (isInitialized && initializedSize == GridSize)
            {
                int count = initializedSize.x * initializedSize.y * initializedSize.z;
                if (gridVelocity != null) gridVelocity.SetData(new Vector3[count]);
                if (gridVelocityTmp != null) gridVelocityTmp.SetData(new Vector3[count]);
                if (gridPressure != null) gridPressure.SetData(new float[count]);
                if (gridPressureTmp != null) gridPressureTmp.SetData(new float[count]);
                if (gridDivergence != null) gridDivergence.SetData(new float[count]);
                if (obstacleMaskBuffer != null) obstacleMaskBuffer.SetData(new int[count]);
                if (openingMaskBuffer != null) openingMaskBuffer.SetData(new int[count]);
            }
            if (obstacleMaskCache != null) System.Array.Clear(obstacleMaskCache, 0, obstacleMaskCache.Length);
            if (openingMaskCache != null) System.Array.Clear(openingMaskCache, 0, openingMaskCache.Length);
        }

        public Bounds GetDomainBounds()
        {
            if (RuntimeModelLookup.TryGetRenderableBounds(out Bounds b))
            {
                // Add 15% padding so openings at mesh boundaries are inside the domain
                b.Expand(b.size * 0.15f);
                // If parallel port centres share a transverse coordinate, put
                // that symmetry plane on a grid face. Shift by at most half a
                // cell without changing mesh dimensions or port areas.
                if (boundaryManager != null && boundaryManager.OpeningCount > 2)
                {
                    var center = b.center;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        float spacing = b.size[axis] / GridSize[axis];
                        if (spacing <= 0f) continue;
                        float? coordinate = null;
                        foreach (var a in boundaryManager.Assignments)
                        {
                            if (a.opening == null || Mathf.Abs(a.opening.normal[axis]) > 0.001f) continue;
                            float value = a.opening.centroid[axis];
                            if (coordinate.HasValue && Mathf.Abs(value - coordinate.Value) > 0.001f * spacing)
                            {
                                coordinate = null;
                                break;
                            }
                            coordinate = value;
                        }
                        if (!coordinate.HasValue) continue;
                        float cell = (coordinate.Value - b.min[axis]) / spacing;
                        center[axis] += spacing * (cell - Mathf.Round(cell));
                    }
                    b.center = center;
                }
                return b;
            }

            Vector3 size = transform.localScale;
            if (size.x < 0.01f || size.y < 0.01f || size.z < 0.01f)
                size = new Vector3(5f, 3f, 3f);
            return new Bounds(transform.position, size);
        }

        void Start()
        {
            InitializeIfNeeded();
            settings.visualizationMode = NormalizeVisualizationMode(settings.visualizationMode);
            ApplyVisualizationState();
            isPaused = true;
        }

        void Update()
        {
            if (!isInitialized) return;

            string currentMode = NormalizeVisualizationMode(settings.visualizationMode);
            if (currentMode != lastVisualizationMode)
            {
                ApplyVisualizationState();
            }

            if (!isPaused && Time.frameCount > 10)
            {
                RunSimulationFrame(Time.deltaTime);
            }
        }

        public void InitializeIfNeeded()
        {
            int gridCount = gridSizeX * gridSizeY * gridSizeZ;
            if (isInitialized && GridSize == initializedSize) return;

            if (boundaryManager == null)
            {
                boundaryManager = FindAnyObjectByType<BoundaryConditionManager>();
            }

            if (pipeShader == null)
            {
                pipeShader = Resources.Load<ComputeShader>("Compute/PipeFlow/PipeFlow3D");
                if (pipeShader == null)
                {
                    Debug.LogError("[PipeFlow] Missing compute shader at Resources/Compute/PipeFlow/PipeFlow3D.compute");
                    return;
                }
            }

            ReleaseBuffers();
            gridVelocity    = ComputeHelper.CreateStructuredBuffer<Vector3>(gridCount);
            gridVelocityTmp = ComputeHelper.CreateStructuredBuffer<Vector3>(gridCount);
            gridPressure    = ComputeHelper.CreateStructuredBuffer<float>(gridCount);
            gridPressureTmp = ComputeHelper.CreateStructuredBuffer<float>(gridCount);
            gridDivergence  = ComputeHelper.CreateStructuredBuffer<float>(gridCount);
            obstacleMaskBuffer = ComputeHelper.CreateStructuredBuffer<int>(gridCount);
            openingMaskBuffer  = ComputeHelper.CreateStructuredBuffer<int>(gridCount);
            openingTypesBuffer = ComputeHelper.CreateStructuredBuffer<int>(16); // max 16 openings

            applyForcesKernel    = pipeShader.FindKernel("ApplyForces");
            advectVelocityKernel = pipeShader.FindKernel("AdvectVelocity");
            diffuseKernel        = pipeShader.FindKernel("DiffuseVelocity");
            vorticityKernel      = pipeShader.FindKernel("VorticityConfinement");
            divergenceKernel     = pipeShader.FindKernel("ComputeDivergence");
            jacobiKernel         = pipeShader.FindKernel("JacobiPressure");
            projectKernel        = pipeShader.FindKernel("ProjectVelocity");
            advectParticlesKernel = pipeShader.FindKernel("AdvectParticles");

            BindBuffers();
            initializedSize = GridSize;
            isInitialized = true;

            gridVelocity.SetData(new Vector3[gridCount]);
            gridVelocityTmp.SetData(new Vector3[gridCount]);
            gridPressure.SetData(new float[gridCount]);
            gridPressureTmp.SetData(new float[gridCount]);
            gridDivergence.SetData(new float[gridCount]);
            obstacleMaskBuffer.SetData(new int[gridCount]);
            openingMaskBuffer.SetData(new int[gridCount]);

            Debug.Log("[PipeFlow] Initialized. Solver: Mesh-driven Navier-Stokes (GPU).");
        }

        void BindBuffers()
        {
            if (pipeShader == null)
                return;

            int gridCount = Mathf.Max(gridSizeX * gridSizeY * gridSizeZ, 1);
            EnsureCoreSolverBuffers(gridCount);

            ComputeHelper.SetBuffer(pipeShader, gridVelocity, "GridVelocity",
                applyForcesKernel, advectVelocityKernel, diffuseKernel, vorticityKernel,
                divergenceKernel, projectKernel, advectParticlesKernel);
            ComputeHelper.SetBuffer(pipeShader, gridVelocityTmp, "GridVelocityTmp",
                advectVelocityKernel, diffuseKernel, vorticityKernel);
            ComputeHelper.SetBuffer(pipeShader, gridPressure, "GridPressure",
                divergenceKernel, jacobiKernel, projectKernel);
            ComputeHelper.SetBuffer(pipeShader, gridPressureTmp, "GridPressureTmp",
                jacobiKernel);
            ComputeHelper.SetBuffer(pipeShader, gridDivergence, "GridDivergence",
                divergenceKernel, jacobiKernel);
            if (obstacleMaskBuffer != null)
            {
                pipeShader.SetBuffer(applyForcesKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(advectVelocityKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(diffuseKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(vorticityKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(divergenceKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(jacobiKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(projectKernel, "ObstacleMask", obstacleMaskBuffer);
                pipeShader.SetBuffer(advectParticlesKernel, "ObstacleMask", obstacleMaskBuffer);
            }
            if (openingMaskBuffer != null)
            {
                ComputeHelper.SetBuffer(pipeShader, openingMaskBuffer, "OpeningMask",
                    applyForcesKernel, advectVelocityKernel, advectParticlesKernel, divergenceKernel, jacobiKernel, projectKernel, diffuseKernel, vorticityKernel);
            }
            if (openingTypesBuffer != null)
            {
                ComputeHelper.SetBuffer(pipeShader, openingTypesBuffer, "OpeningTypes",
                    applyForcesKernel, advectVelocityKernel, jacobiKernel, projectKernel);
            }
        }

        void RunSimulationFrame(float frameTime)
        {
            if (isPaused) return;
            if (GridSize != initializedSize) InitializeIfNeeded();
            if (!isInitialized) return;
            if (!HasValidBoundaryAssignments())
                return;
            float clampedFrameTime = Mathf.Min(frameTime, 0.05f);
            float timeStep = clampedFrameTime / Mathf.Max(1, settings.iterationsPerFrame) * settings.timeScale;
            currentStepTime = timeStep;
            for (int i = 0; i < settings.iterationsPerFrame; i++)
                RunSimulationStep();
        }

        public float PeakInletSpeed()
        {
            if (boundaryManager == null) return settings.inletVelocity;
            float peak = 0f;
            foreach (var a in boundaryManager.Assignments)
                if (a.type == BoundaryType.Inlet)
                    peak = Mathf.Max(peak, a.inletOverride > 0f ? a.inletOverride : settings.inletVelocity);
            return peak;
        }

        void RunSimulationStep()
        {
            if (!isInitialized) return;

            int inputs = InputsHash();
            if (inputs != historyInputs)
            {
                historyInputs = inputs;
                InvalidateDiagnostics();
            }
            if (boundaryManager != null) boundaryManager.SyncPortGeometry();
            Bounds domain = GetDomainBounds();
            Vector3 boundsCenter = domain.center;
            Vector3 boundsSize = domain.size;
            lastBoundsCenter = boundsCenter;
            lastBoundsSize = boundsSize;

            Vector3 cellSize = new Vector3(
                Mathf.Max(boundsSize.x / gridSizeX, 1e-3f),
                Mathf.Max(boundsSize.y / gridSizeY, 1e-3f),
                Mathf.Max(boundsSize.z / gridSizeZ, 1e-3f));
            lastCellSize = cellSize;

            float minCell = Mathf.Min(cellSize.x, Mathf.Min(cellSize.y, cellSize.z));
            float safeDt = Mathf.Clamp(
                Mathf.Min(currentStepTime, minCell / Mathf.Max(PeakInletSpeed(), diagnostics.valid ? Mathf.Max(diagnostics.maxVelocity, 1f) : 1f) * 0.4f),
                1e-8f, 0.05f);

            Vector3 flowDir = ResolveFlowDirection();
            int gridCount = gridSizeX * gridSizeY * gridSizeZ;

            pipeShader.SetInt("gridSizeX", gridSizeX);
            pipeShader.SetInt("gridSizeY", gridSizeY);
            pipeShader.SetInt("gridSizeZ", gridSizeZ);
            pipeShader.SetInt("gridCount", gridCount);
            pipeShader.SetInt("particleCount", 0);
            pipeShader.SetFloat("deltaTime", safeDt);
            pipeShader.SetFloat("viscosity", Mathf.Max(settings.dynamicViscosity, 1e-6f) / (Mathf.Max(settings.fluidDensity, 1e-4f) * Mathf.Max(1, diffusionIterations)));
            pipeShader.SetFloat("velocityDamping", velocityDamping);
            pipeShader.SetFloat("inletVelocity", PeakInletSpeed());
            pipeShader.SetFloat("turbulenceIntensity", Mathf.Clamp01(settings.turbulenceIntensity * 0.01f));
            pipeShader.SetFloat("vorticityStrength", Mathf.Max(0f, vorticityConfinement));
            pipeShader.SetVector("flowDirection", flowDir);
            pipeShader.SetVector("boundsCenter", boundsCenter);
            pipeShader.SetVector("boundsSize", boundsSize);
            pipeShader.SetVector("cellSize", cellSize);
            pipeShader.SetFloat("timeValue", Time.time);

            // Update opening types from BoundaryConditionManager
            UpdateOpeningTypesBuffer();

            // Build inverted obstacle mask from the loaded model
            UpdateObstacleMaskIfNeeded(GetLoadedModelRoot(), domain, gridCount);
            pipeShader.SetInt("openingCount", cachedOpeningCount);

            if (cachedOpeningCount < 2)
            {
                diagnostics.valid = false;
                return;
            }
            for (int i = 0; i < boundaryManager.Assignments.Count; i++)
            {
                var a = boundaryManager.Assignments[i];
                openingNormals[i].w = a.inletOverride > 0f ? a.inletOverride : settings.inletVelocity;
            }
            pipeShader.SetVectorArray("openingNormals", openingNormals);

            // Dispatch solver
            ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, applyForcesKernel);
            ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, advectVelocityKernel);
            Swap(ref gridVelocity, ref gridVelocityTmp); BindBuffers();

            for (int i = 0; i < diffusionIterations; i++)
            {
                ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, diffuseKernel);
                Swap(ref gridVelocity, ref gridVelocityTmp); BindBuffers();
            }

            if (vorticityConfinement > 1e-4f)
            {
                ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, vorticityKernel);
                Swap(ref gridVelocity, ref gridVelocityTmp); BindBuffers();
            }

            // Pressure is stored as dt*p/rho. Warm-start the next Poisson
            // solve in the new step's units so gradients propagate around bends.
            pipeShader.SetInt("preservePressure", 0);
            pipeShader.SetFloat("pressureRescale", lastStepSeconds > 0f ? safeDt / lastStepSeconds : 0f);
            lastStepSeconds = safeDt;
            ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, divergenceKernel);

            for (int i = 0; i < pressureIterations; i++)
            {
                ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, jacobiKernel);
                Swap(ref gridPressure, ref gridPressureTmp); BindBuffers();
            }

            ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, projectKernel);

            if (!readback.Pending && Time.time >= nextDiagnosticsTime)
            {
                RequestDiagnostics(safeDt);
                nextDiagnosticsTime = Time.time + 0.35f;
            }
        }

        public Vector3 ResolveFlowDirection()
        {
            switch (flowAxis)
            {
                case WindTunnelFlowAxis.LocalX: return transform.right;
                case WindTunnelFlowAxis.LocalY: return transform.up;
                case WindTunnelFlowAxis.LocalZ: return transform.forward;
                default: return Vector3.right;
            }
        }

        Transform GetLoadedModelRoot()
        {
            var model = RuntimeModelLookup.GetLoadedModel();
            return model != null ? model.transform : null;
        }

        public bool TryGetVelocityFieldSnapshot(
            out Vector3[] velocities,
            out Vector3 origin,
            out Vector3 cellSize,
            out int sizeX,
            out int sizeY,
            out int sizeZ)
        {
            velocities = null;
            sizeX = gridSizeX;
            sizeY = gridSizeY;
            sizeZ = gridSizeZ;

            Bounds domain = GetDomainBounds();
            cellSize = new Vector3(
                Mathf.Max(domain.size.x / Mathf.Max(1, gridSizeX), 1e-3f),
                Mathf.Max(domain.size.y / Mathf.Max(1, gridSizeY), 1e-3f),
                Mathf.Max(domain.size.z / Mathf.Max(1, gridSizeZ), 1e-3f));
            origin = domain.center - domain.extents;

            if (!isInitialized || gridVelocity == null)
                return false;

            int gridCount = gridSizeX * gridSizeY * gridSizeZ;
            if (gridCount <= 0)
                return false;

            if (diagnosticsVelocityCache == null || diagnosticsVelocityCache.Length != gridCount) return false;
            velocities = diagnosticsVelocityCache;
            return true;
        }

        /// <summary>
        /// Returns the inverted obstacle mask (0 = fluid, 1 = wall) for external use.
        /// </summary>
        public int[] GetObstacleMask() => obstacleMaskCache;

        /// <summary>
        /// Returns the opening mask for external use.
        /// </summary>
        public int[] GetOpeningMask() => openingMaskCache;

        void UpdateObstacleMaskIfNeeded(Transform obstacleRoot, Bounds domain, int gridCount)
        {
            if (obstacleMaskBuffer == null || gridCount <= 0)
                return;

            if (obstacleMaskCache == null || obstacleMaskCache.Length != gridCount)
            {
                obstacleMaskCache = new int[gridCount];
                openingMaskCache = new int[gridCount];
                hasObstacleMaskSignature = false;
            }

            int signature = ComputeObstacleMaskSignature(obstacleRoot, domain);
            if (boundaryManager != null)
                foreach (var assignment in boundaryManager.Assignments)
                {
                    signature = signature * 31 + (int)assignment.type;
                    var port = assignment.opening;
                    if (port == null) continue;
                    signature = signature * 31 + port.GetHashCode();
                    signature = signature * 31 + port.centroid.GetHashCode();
                    signature = signature * 31 + port.normal.GetHashCode();
                    signature = signature * 31 + port.radius.GetHashCode();
                }
            if (hasObstacleMaskSignature && signature == obstacleMaskSignature)
                return;

            // A readback requested for a previous mesh or port assignment is stale.
            InvalidateDiagnostics();
            detectedOpenings.Clear();
            cachedOpeningCount = cachedFluidCellCount = 0;
            obstacleMaskSignature = signature;
            hasObstacleMaskSignature = true;
            System.Array.Clear(obstacleMaskCache, 0, obstacleMaskCache.Length);
            System.Array.Clear(openingMaskCache, 0, openingMaskCache.Length);

            if (obstacleRoot != null)
            {
                // Get openings from boundary manager to seed the voxelization
                var detectedOps = new List<DetectedOpening>();
                if (boundaryManager != null)
                {
                    foreach (var a in boundaryManager.Assignments)
                        detectedOps.Add(a.opening);
                }

                int fluidCount, openCount;
                bool ok = ObstacleVoxelizer.BuildInvertedMask(
                    obstacleRoot,
                    domain,
                    gridSizeX, gridSizeY, gridSizeZ,
                    obstacleMaskCache,
                    openingMaskCache,
                    detectedOps,
                    out fluidCount,
                    out openCount);

                cachedFluidCellCount = fluidCount;
                cachedOpeningCount = openCount;

                if (ok)
                {
                    Debug.Log($"[PipeFlow] Inverted voxelization: {fluidCount} fluid cells, {openCount} openings detected.");
                    BuildOpeningInfoList(domain, detectedOps);
                    // An unused branch is capped. Keep its adjacent bore cells as
                    // ordinary fluid cells so wall flux is zero on the cap.
                    for (int i = 0; i < gridCount; i++)
                        if (openingMaskCache[i] > 0 && openingTypes[openingMaskCache[i] - 1] == 0)
                            openingMaskCache[i] = 0;
                }
                else
                {
                    cachedOpeningCount = cachedFluidCellCount = 0;
                    detectedOpenings.Clear();
                    Array.Clear(openingMaskCache, 0, gridCount);
                    Array.Fill(obstacleMaskCache, 1);
                    Debug.LogWarning("[PipeFlow] Inverted voxelization failed — model may not be a closed pipe.");
                }
            }

            if (obstacleRoot == null) Array.Fill(obstacleMaskCache, 1);
            obstacleMaskBuffer.SetData(obstacleMaskCache);
            openingMaskBuffer.SetData(openingMaskCache);
            BindBuffers();
        }

        readonly Vector4[] openingNormals = new Vector4[16];

        void BuildOpeningInfoList(Bounds domain, List<DetectedOpening> ports)
        {
            detectedOpenings.Clear();
            if (openingMaskCache == null) return;

            // Group cells by opening ID and compute centroid + normal
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < openingMaskCache.Length; i++)
            {
                int oid = openingMaskCache[i];
                if (oid <= 0) continue;
                if (!groups.ContainsKey(oid))
                    groups[oid] = new List<int>();
                groups[oid].Add(i);
            }

            Vector3 minB = domain.center - domain.extents;

            foreach (var kv in groups)
            {
                Vector3 centroid = Vector3.zero;
                Vector3 normal = Vector3.zero;
                foreach (int idx in kv.Value)
                {
                    int x = idx % gridSizeX;
                    int yz = idx / gridSizeX;
                    int y = yz % gridSizeY;
                    int z = yz / gridSizeY;

                    Vector3 cellCenter = minB + new Vector3(
                        (x + 0.5f) * lastCellSize.x,
                        (y + 0.5f) * lastCellSize.y,
                        (z + 0.5f) * lastCellSize.z);
                    centroid += cellCenter;

                }
                centroid /= kv.Value.Count;
                var port = ports[kv.Key - 1];
                normal = port.normal.normalized;
                if (Vector3.Dot(port.centroid - centroid, normal) < 0f) normal = -normal;
                openingNormals[kv.Key - 1] = normal;

                detectedOpenings.Add(new OpeningInfo
                {
                    id = kv.Key,
                    position = centroid,
                    normal = normal,
                    radius = port.radius,
                    cellCount = kv.Value.Count
                });
            }
            detectedOpenings.Sort((a, b) => a.id.CompareTo(b.id));
        }

        int ComputeObstacleMaskSignature(Transform obstacleRoot, Bounds domain)
        {
            int hash = 17;
            hash = hash * 31 + gridSizeX;
            hash = hash * 31 + gridSizeY;
            hash = hash * 31 + gridSizeZ;
            hash = hash * 31 + Quantize(domain.center.x, 100f);
            hash = hash * 31 + Quantize(domain.center.y, 100f);
            hash = hash * 31 + Quantize(domain.center.z, 100f);
            hash = hash * 31 + Quantize(domain.size.x, 100f);
            hash = hash * 31 + Quantize(domain.size.y, 100f);
            hash = hash * 31 + Quantize(domain.size.z, 100f);

            if (obstacleRoot != null)
            {
                Vector3 pos = obstacleRoot.position;
                Vector3 scale = obstacleRoot.lossyScale;
                Vector3 euler = obstacleRoot.rotation.eulerAngles;
                hash = hash * 31 + obstacleRoot.GetInstanceID();
                hash = hash * 31 + Quantize(pos.x, 100f);
                hash = hash * 31 + Quantize(pos.y, 100f);
                hash = hash * 31 + Quantize(pos.z, 100f);
                hash = hash * 31 + Quantize(scale.x, 100f);
                hash = hash * 31 + Quantize(scale.y, 100f);
                hash = hash * 31 + Quantize(scale.z, 100f);
                hash = hash * 31 + Quantize(euler.x, 10f);
                hash = hash * 31 + Quantize(euler.y, 10f);
                hash = hash * 31 + Quantize(euler.z, 10f);
            }

            return hash;
        }

        static int Quantize(float value, float scale)
        {
            if (!float.IsFinite(value)) return 0;
            return Mathf.RoundToInt(value * scale);
        }

        void RequestDiagnostics(float dt)
        {
            // Measure residual divergence after projection without clearing its pressure.
            pipeShader.SetInt("preservePressure", 1);
            ComputeHelper.Dispatch(pipeShader, gridSizeX, gridSizeY, gridSizeZ, divergenceKernel);
            pipeShader.SetInt("preservePressure", 0);
            readback.Request(gridVelocity, gridPressure, gridDivergence, Mathf.Max(settings.fluidDensity, 1e-4f), dt, ComputeDiagnosticsFromCache);
        }

        void ComputeDiagnosticsFromCache()
        {
            if (GridSize != initializedSize) return;
            int gridCount = diagnosticsVelocityCache.Length;
            float sumSpeed = 0f, maxSpeed = 0f, sumAbsDiv = 0f;
            int fluidCellCount = 0;

            for (int i = 0; i < gridCount; i++)
            {
                // Only count fluid cells (not walls)
                if (obstacleMaskCache != null && obstacleMaskCache.Length > i && obstacleMaskCache[i] != 0)
                    continue;

                float s = diagnosticsVelocityCache[i].magnitude;
                sumSpeed += s;
                if (s > maxSpeed) maxSpeed = s;
                fluidCellCount++;
                sumAbsDiv += Mathf.Abs(diagnosticsDivergenceCache[i]);
            }
            float meanVelocity = fluidCellCount > 0 ? sumSpeed / fluidCellCount : 0f;

            // Integrate signed normal velocity at each circular port.
            float flowRate = 0f, outletFlowRate = 0f, inletPressure = 0f, outletPressure = 0f;
            Vector3 inletCenter = default, outletCenter = default;
            float inletArea = 0f, outletArea = 0f, leakFlow = 0f, pipeRe = 0f, hydraulicDiameter = 0f;
            var summary = new System.Text.StringBuilder();
            var csv = new System.Text.StringBuilder("id,role,x_m,y_m,z_m,diameter_m,cells,outward_mps,outward_m3s,mean_gauge_Pa,Re,density_kgm3,viscosity_Pas,nx,ny,nz\n");
            foreach (var port in detectedOpenings)
            {
                if (port.cellCount <= 0) { history.Clear(); diagnostics.valid = false; return; }
                var assignment = boundaryManager.Assignments[port.id - 1];
                if (assignment.type == BoundaryType.Unassigned)
                {
                    summary.AppendLine($"#{port.id}   Closed");
                    continue;
                }
                float area = Mathf.PI * port.radius * port.radius;
                float pressure = AveragePressureAtOpening(port);
                float outward = 0f;
                for (int i = 0; i < gridCount; i++)
                    if (openingMaskCache[i] == port.id)
                        outward += Vector3.Dot(diagnosticsVelocityCache[i], port.normal);
                float flux = area * outward / port.cellCount;
                if (!float.IsFinite(flux + pressure + area) || area <= 0f)
                {
                    history.Clear();
                    diagnostics.valid = false;
                    return;
                }
                float speed = outward / port.cellCount;
                float re = settings.fluidDensity * Mathf.Abs(speed) * 2f * port.radius / Mathf.Max(settings.dynamicViscosity, 1e-6f);
                string role = assignment.leak ? "Leak" : assignment.type.ToString();
                float forward = assignment.type == BoundaryType.Inlet ? -flux : flux;
                string direction = forward < 0 ? "  BACKFLOW" : "";
                summary.AppendLine($"#{port.id}   {role}   {forward * 1000f:G4} L/s{direction}");
                summary.AppendLine($"{Mathf.Abs(speed):G3} m/s   {pressure:G4} Pa   Re {re:G3}");
                var pos = assignment.opening.centroid;
                csv.AppendLine(FormattableString.Invariant($"{port.id},{role},{pos.x:R},{pos.y:R},{pos.z:R},{2f*port.radius:R},{port.cellCount},{speed:R},{flux:R},{pressure:R},{re:R},{settings.fluidDensity:R},{settings.dynamicViscosity:R},{gridSizeX},{gridSizeY},{gridSizeZ}"));
                if (assignment.leak) leakFlow += flux;
                if (openingTypes[port.id - 1] == 1)
                {
                    pipeRe = Mathf.Max(pipeRe, re);
                    hydraulicDiameter = Mathf.Max(hydraulicDiameter, 2f * port.radius);
                    inletPressure += pressure * area;
                    inletCenter = port.position;
                    inletArea += area;
                    flowRate -= flux;
                }
                else if (openingTypes[port.id - 1] == 2)
                {
                    outletPressure += pressure * area;
                    outletCenter = port.position;
                    outletArea += area;
                    outletFlowRate += flux;
                }
            }
            if (inletArea <= 0 || outletArea <= 0) { diagnostics.valid = false; return; }
            float pressureDrop = inletPressure / inletArea - outletPressure / outletArea;
            float wallShear = EstimateWallShearStress(gridCount);

            float bulk = Mathf.Abs(flowRate / inletArea);
            float divergence = sumAbsDiv / Mathf.Max(fluidCellCount, 1);
            diagnostics = new PipeFlowDiagnostics
            {
                valid = true,
                meanVelocity = meanVelocity,
                maxVelocity = maxSpeed,
                pressureDrop = pressureDrop,
                wallShear = wallShear,
                divergenceL1 = sumAbsDiv / Mathf.Max(fluidCellCount, 1),
                portSummary = summary.ToString().TrimEnd(),
                portCsv = csv.ToString(),
                leakFlowRate = leakFlow,
                flowRate = flowRate,
                outletFlowRate = outletFlowRate,
                portSpacing = detectedOpenings.Count == 2 ? Vector3.Distance(inletCenter, outletCenter) : 0f,
                stability = history.Record(flowRate, outletFlowRate, pressureDrop, 0.5f * settings.fluidDensity * bulk * bulk,
                    divergence * hydraulicDiameter / Mathf.Max(bulk, 1e-6f)),
                fluidCellCount = fluidCellCount,
                openingCount = cachedOpeningCount,
                pipeReynolds = pipeRe
            };

            OnSimulationCompleted?.Invoke();
        }

        float AveragePressureAtOpening(OpeningInfo opening)
        {
            if (openingMaskCache == null || diagnosticsPressureCache == null) return 0f;
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < openingMaskCache.Length; i++)
            {
                if (openingMaskCache[i] == opening.id)
                {
                    sum += diagnosticsPressureCache[i];
                    count++;
                }
            }
            return count > 0 ? sum / count : 0f;
        }

        float EstimateWallShearStress(int gridCount)
        {
            if (obstacleMaskCache == null || diagnosticsVelocityCache == null) return 0f;
            // Viscous contribution only. Area-weight the wall faces and use
            // tangential velocity and half-cell distance to the no-slip wall.
            float weighted = 0f, area = 0f;
            for (int i = 0; i < gridCount; i++)
            {
                if (obstacleMaskCache[i] != 0 || openingMaskCache[i] != 0) continue;
                Vector3 v = diagnosticsVelocityCache[i];
                void Face(int neighbor, float normal, float spacing, float face)
                {
                    if (neighbor < 0 || neighbor >= gridCount || obstacleMaskCache[neighbor] == 0) return;
                    weighted += face * Mathf.Sqrt(Mathf.Max(0f, v.sqrMagnitude - normal * normal)) * 2f / spacing;
                    area += face;
                }
                var h = lastCellSize;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Face(i + sign, v.x, h.x, h.y * h.z);
                    Face(i + sign * gridSizeX, v.y, h.y, h.x * h.z);
                    Face(i + sign * gridSizeX * gridSizeY, v.z, h.z, h.x * h.y);
                }
            }
            return area > 0f ? settings.dynamicViscosity * weighted / area : 0f;
        }

        int Flatten(int x, int y, int z)
        {
            return x + gridSizeX * (y + gridSizeY * z);
        }

        static void Swap(ref ComputeBuffer a, ref ComputeBuffer b)
        {
            (a, b) = (b, a);
        }

        void InvalidateDiagnostics()
        {
            history.Clear();
            lastStepSeconds = 0f;
            readback.Cancel();
            readback = new GridDiagnosticsReadback();
            diagnostics.valid = false;
            nextDiagnosticsTime = 0f;
        }

        void ReleaseBuffers()
        {
            InvalidateDiagnostics();
            ComputeHelper.Release(gridVelocity, gridVelocityTmp, gridPressure, gridPressureTmp,
                gridDivergence, obstacleMaskBuffer);
            if (openingMaskBuffer != null)
            {
                openingMaskBuffer.Release();
                openingMaskBuffer = null;
            }
            if (openingTypesBuffer != null)
            {
                openingTypesBuffer.Release();
                openingTypesBuffer = null;
            }
            gridVelocity = gridVelocityTmp = null;
            gridPressure = gridPressureTmp = null;
            gridDivergence = null;
            obstacleMaskBuffer = null;
            obstacleMaskCache = null;
            openingMaskCache = null;
            hasObstacleMaskSignature = false;
            isInitialized = false;
        }

        readonly int[] openingTypes = new int[16];

        void UpdateOpeningTypesBuffer()
        {
            if (openingTypesBuffer == null) return;
            if (boundaryManager == null) boundaryManager = FindAnyObjectByType<BoundaryConditionManager>();
            if (boundaryManager == null) return;

            var assignments = boundaryManager.Assignments;
            Array.Clear(openingTypes, 0, openingTypes.Length);
            for (int i = 0; i < Mathf.Min(assignments.Count, 16); i++)
            {
                // Mapping: Unassigned=0, Inlet=1, Outlet=2
                // BoundaryType enum: Unassigned=0, Inlet=1, Outlet=2
                openingTypes[i] = (int)assignments[i].type;
            }
            openingTypesBuffer.SetData(openingTypes);
        }

        public bool TryGetPressureRange(out float minPressure, out float maxPressure)
        {
            minPressure = 0f;
            maxPressure = 0f;
            if (diagnosticsPressureCache == null || obstacleMaskCache == null)
                return false;

            bool found = false;
            int count = Mathf.Min(diagnosticsPressureCache.Length, obstacleMaskCache.Length);
            for (int i = 0; i < count; i++)
            {
                if (obstacleMaskCache[i] != 0)
                    continue;

                float pressure = diagnosticsPressureCache[i];
                if (!float.IsFinite(pressure))
                    continue;

                if (!found)
                {
                    minPressure = pressure;
                    maxPressure = pressure;
                    found = true;
                }
                else
                {
                    if (pressure < minPressure) minPressure = pressure;
                    if (pressure > maxPressure) maxPressure = pressure;
                }
            }

            return found;
        }

        public bool TryGetWallShearRange(out float minWallShear, out float maxWallShear)
        {
            minWallShear = 0f;
            maxWallShear = 0f;
            if (diagnosticsVelocityCache == null || obstacleMaskCache == null)
                return false;

            float sampleStep = Mathf.Max(Mathf.Min(lastCellSize.x, Mathf.Min(lastCellSize.y, lastCellSize.z)), 1e-3f);
            float viscosity = Mathf.Max(settings.dynamicViscosity, 1e-6f);
            bool found = false;
            int count = Mathf.Min(diagnosticsVelocityCache.Length, obstacleMaskCache.Length);
            for (int i = 0; i < count; i++)
            {
                if (obstacleMaskCache[i] != 0)
                    continue;

                float speed = diagnosticsVelocityCache[i].magnitude;
                if (!float.IsFinite(speed))
                    continue;

                float wallShear = viscosity * speed / Mathf.Max(sampleStep, 1e-4f);
                if (!found)
                {
                    minWallShear = wallShear;
                    maxWallShear = wallShear;
                    found = true;
                }
                else
                {
                    if (wallShear < minWallShear) minWallShear = wallShear;
                    if (wallShear > maxWallShear) maxWallShear = wallShear;
                }
            }

            return found;
        }

        public bool TrySampleSurfaceScalars(Vector3 worldPosition, Vector3 worldNormal, out float pressure, out float wallShear)
        {
            pressure = 0f;
            wallShear = 0f;
            if (diagnosticsVelocityCache == null || diagnosticsPressureCache == null || obstacleMaskCache == null)
                return false;

            float sampleStep = Mathf.Max(Mathf.Min(lastCellSize.x, Mathf.Min(lastCellSize.y, lastCellSize.z)), 1e-3f);
            Vector3 normal = worldNormal.sqrMagnitude > 1e-8f ? worldNormal.normalized : Vector3.up;
            bool found = false;
            float bestSpeed = -1f;

            TrySurfaceDirection(worldPosition, normal, sampleStep, ref found, ref bestSpeed, ref pressure, ref wallShear);
            TrySurfaceDirection(worldPosition, -normal, sampleStep, ref found, ref bestSpeed, ref pressure, ref wallShear);
            return found;
        }

        public bool TrySampleField(Vector3 worldPosition, out Vector3 velocity, out float pressure)
        {
            velocity = Vector3.zero;
            pressure = 0f;

            if (diagnosticsVelocityCache == null || diagnosticsPressureCache == null || obstacleMaskCache == null)
                return false;

            if (!TryGetCellCoordinates(worldPosition, out int x, out int y, out int z))
                return false;

            int index = Flatten(x, y, z);
            if (index < 0 || index >= obstacleMaskCache.Length || obstacleMaskCache[index] != 0)
                return false;

            velocity = diagnosticsVelocityCache[index];
            pressure = diagnosticsPressureCache[index];
            return float.IsFinite(velocity.x) && float.IsFinite(velocity.y) && float.IsFinite(velocity.z) && float.IsFinite(pressure);
        }

        private void TrySurfaceDirection(
            Vector3 worldPosition,
            Vector3 direction,
            float sampleStep,
            ref bool found,
            ref float bestSpeed,
            ref float pressure,
            ref float wallShear)
        {
            float[] offsets = { 0.45f, 0.85f, 1.25f };
            for (int i = 0; i < offsets.Length; i++)
            {
                float offset = sampleStep * offsets[i];
                Vector3 samplePosition = worldPosition + direction * offset;
                if (!TrySampleField(samplePosition, out Vector3 velocity, out float sampledPressure))
                    continue;

                Vector3 tangentVelocity = Vector3.ProjectOnPlane(velocity, direction.normalized);
                float tangentialSpeed = tangentVelocity.magnitude;
                if (tangentialSpeed <= bestSpeed)
                    continue;

                bestSpeed = tangentialSpeed;
                pressure = sampledPressure;
                wallShear = Mathf.Max(settings.dynamicViscosity, 1e-6f) * tangentialSpeed / Mathf.Max(offset, 1e-4f);
                found = true;
            }
        }

        void EnsureCoreSolverBuffers(int gridCount)
        {
            EnsureStructuredBuffer<Vector3>(ref gridVelocity, gridCount);
            EnsureStructuredBuffer<Vector3>(ref gridVelocityTmp, gridCount);
            EnsureStructuredBuffer<float>(ref gridPressure, gridCount);
            EnsureStructuredBuffer<float>(ref gridPressureTmp, gridCount);
            EnsureStructuredBuffer<float>(ref gridDivergence, gridCount);
            EnsureStructuredBuffer<int>(ref obstacleMaskBuffer, gridCount);
            EnsureStructuredBuffer<int>(ref openingMaskBuffer, gridCount);

            if (openingTypesBuffer == null || !openingTypesBuffer.IsValid() || openingTypesBuffer.count != 16)
            {
                if (openingTypesBuffer != null)
                {
                    openingTypesBuffer.Release();
                }
                openingTypesBuffer = ComputeHelper.CreateStructuredBuffer<int>(16);
                openingTypesBuffer.SetData(new int[16]);
            }
        }

        void EnsureStructuredBuffer<T>(ref ComputeBuffer buffer, int count)
        {
            int safeCount = Mathf.Max(count, 1);
            if (buffer != null && buffer.IsValid() && buffer.count == safeCount)
                return;

            ComputeHelper.CreateStructuredBuffer<T>(ref buffer, safeCount);
        }

        private bool TryGetCellCoordinates(Vector3 worldPosition, out int x, out int y, out int z)
        {
            x = y = z = 0;
            if (lastBoundsSize.x <= 0f || lastBoundsSize.y <= 0f || lastBoundsSize.z <= 0f)
                return false;

            Vector3 min = lastBoundsCenter - lastBoundsSize * 0.5f;
            float fx = (worldPosition.x - min.x) / Mathf.Max(lastCellSize.x, 1e-5f);
            float fy = (worldPosition.y - min.y) / Mathf.Max(lastCellSize.y, 1e-5f);
            float fz = (worldPosition.z - min.z) / Mathf.Max(lastCellSize.z, 1e-5f);

            x = Mathf.FloorToInt(fx);
            y = Mathf.FloorToInt(fy);
            z = Mathf.FloorToInt(fz);
            return x >= 0 && x < gridSizeX && y >= 0 && y < gridSizeY && z >= 0 && z < gridSizeZ;
        }

        private void ApplyVisualizationState()
        {
            string normalized = NormalizeVisualizationMode(settings.visualizationMode);
            if (normalized == lastVisualizationMode) return;
            lastVisualizationMode = normalized;

            bool surfaceMode = string.Equals(normalized, VisualizationSurfacePressure, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, VisualizationSurfaceFriction, StringComparison.OrdinalIgnoreCase);

            if (surfaceMode)
            {
                EnsureSurfaceVisualizers();
            }

            var visualizers = FindObjectsByType<InternalSurfacePressureVisualizer>(FindObjectsSortMode.None);
            for (int i = 0; i < visualizers.Length; i++)
            {
                var visualizer = visualizers[i];
                if (visualizer == null)
                    continue;

                if (string.Equals(normalized, VisualizationSurfaceFriction, StringComparison.OrdinalIgnoreCase))
                {
                    visualizer.enabled = true;
                    visualizer.SetSurfaceMode(InternalSurfacePressureVisualizer.SurfaceMode.Friction);
                    visualizer.UpdateSurfaceColors();
                }
                else if (string.Equals(normalized, VisualizationSurfacePressure, StringComparison.OrdinalIgnoreCase))
                {
                    visualizer.enabled = true;
                    visualizer.SetSurfaceMode(InternalSurfacePressureVisualizer.SurfaceMode.Pressure);
                    visualizer.UpdateSurfaceColors();
                }
                else
                {
                    visualizer.enabled = false;
                }
            }
        }

        private void EnsureSurfaceVisualizers()
        {
            Transform modelRoot = GetLoadedModelRoot();
            if (modelRoot == null)
                return;

            var renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null || !HasTriangleSubmesh(mesh))
                    continue;

                if (renderer.GetComponent<InternalSurfacePressureVisualizer>() == null)
                {
                    renderer.gameObject.AddComponent<InternalSurfacePressureVisualizer>();
                }
            }
        }

        private static bool HasTriangleSubmesh(Mesh mesh)
        {
            if (mesh == null)
                return false;

            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                if (mesh.GetTopology(i) == MeshTopology.Triangles)
                    return true;
            }

            return false;
        }

        void OnDestroy() { ReleaseBuffers(); }
    }
}
