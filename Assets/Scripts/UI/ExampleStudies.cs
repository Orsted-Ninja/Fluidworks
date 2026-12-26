using System.Collections;
using System.IO;
using AeroFlow.Core;
using AeroFlow.Managers;
using AeroFlow.Sim3D.PipeFlow;
using UnityEngine;
using UnityEngine.UIElements;

namespace AeroFlow.UI
{
    public partial class MainScreenController
    {
        VisualElement _examples, _studyReadout, _studyTools;
        Label _sampleStatus, _studyTitle, _studyValues;
        Button _studyAction, _studyView;
        GameObject _exampleModel;
        bool _startingStudy, _sideView;
        float _nextStudyUpdate;

        void BindExampleStudies(VisualElement root)
        {
            _examples = root.Q("example-studies");
            _sampleStatus = root.Q<Label>("study-loading");
            _studyReadout = root.Q("study-readout");
            _studyTools = root.Q("study-tools");
            _studyTitle = root.Q<Label>("study-title");
            _studyValues = root.Q<Label>("study-values");
            _studyAction = root.Q<Button>("study-action");
            _studyView = root.Q<Button>("study-view");
            if (_examples == null || _studyReadout == null) return;
            root.Q<Button>("run-open-wheel").clicked += () => StartExample(false);
            root.Q<Button>("run-straight-pipe").clicked += () => StartExample(true);
            _studyAction.clicked += ChangeExampleCondition;
            _studyView.clicked += () => SetExampleView(!_sideView);
        }

        void StartExample(bool pipe)
        {
            if (_startingStudy) return;
            _startingStudy = true;
            _examples.SetEnabled(false);
            _homeGroupProjectActions.SetEnabled(false);
            _sampleStatus.style.display = DisplayStyle.Flex;
            _sampleStatus.text = pipe ? "Loading pipe and detecting ports..." : "Loading the open-wheel model...";
            StartCoroutine(LoadExample(pipe));
        }

        IEnumerator LoadExample(bool pipe)
        {
            bool ready = false;
            try
            {
                while (_isLoadingEnv) yield return null;
                string path = Path.Combine(Application.streamingAssetsPath, "Studies",
                    pipe ? "StraightPipe.glb" : "OpenWheel.glb");
                if (!File.Exists(path)) yield break;
                _currentTemplateId = pipe ? WorkflowTemplateCatalog.InternalFlow : WorkflowTemplateCatalog.ExternalAero;
                if (pipe) LoadPipeFlow();
                else LoadWindTunnel();
                while (_isLoadingEnv) yield return null;
                yield return null;
                var loader = FindAnyObjectByType<RuntimeModelLoader>();
                if (loader == null || (pipe ? _guidePipe == null : _guideWind == null)) yield break;
                if (!pipe)
                {
                    _guideWind.ApplyF1BalancedProfile();
                    var enclosure = _guideWind.GetComponent<AeroFlow.Visualization.WindTunnelEnclosure>();
                    if (enclosure != null)
                    {
                        enclosure.showFrame = false;
                        enclosure.MarkDirty();
                    }
                    var settings = _guideWind.settings;
                    settings.fixedAirspeed = false;
                    settings.inletVelocity = 30f;
                    settings.angleOfAttack = 0f;
                    settings.inletSource = "Auto";
                    settings.useCustomInletDirection = false;
                    settings.flipVehicleDirection = false;
                    settings.streamlineDensity = 112;
                    _guideWind.useRawSolverDataOnly = true;
                }

                bool imported = false;
                loader.LoadModelWithCompletion(path, null, () => imported = true);
                float deadline = Time.realtimeSinceStartup + 45f;
                while (!imported && Time.realtimeSinceStartup < deadline) yield return null;
                if (!imported || !loader.HasLoadedModel()) yield break;
                if (pipe)
                {
                    var ports = _guidePipe.GetComponent<BoundaryConditionManager>();
                    if (ports == null) ports = _guidePipe.gameObject.AddComponent<BoundaryConditionManager>();
                    _guidePipe.boundaryManager = ports;
                    ports.DetectOpenings();
                    if (ports.OpeningCount != 2) yield break;
                    int left = ports.Assignments[0].opening.centroid.x < ports.Assignments[1].opening.centroid.x ? 0 : 1;
                    ports.SetBoundaryType(left, BoundaryType.Inlet);
                    ports.SetBoundaryType(1 - left, BoundaryType.Outlet);
                    _guidePipe.InvalidateBoundaryState();
                    _guidePipe.settings.inletVelocity = 2f;
                    _guidePipe.pressureIterations = 64;
                    _guidePipe.settings.turbulenceIntensity = 0f;
                    _guidePipe.SetVisualizationMode(PipeFlowSimulation3D.VisualizationStreamlines);
                    ShowAndBindPropertiesView("pipeboundary");
                }
                else
                {
                    _guideWind.ResetSimulation();
                    _guideWind.SetVisualizationMode(WindTunnelSimulation3D.VisualizationStreamlines);
                }
                _exampleModel = loader.GetLoadedModelInstance();
                if (pipe)
                {
                    // Darken the sample shell for contrast with the X-ray overlay.
                    var tint = new MaterialPropertyBlock();
                    var color = new Color(0.085f, 0.18f, 0.26f, 1f);
                    foreach (var renderer in _exampleModel.GetComponentsInChildren<MeshRenderer>())
                    {
                        renderer.GetPropertyBlock(tint);
                        tint.SetColor("_BaseColor", color);
                        tint.SetColor("_Color", color);
                        renderer.SetPropertyBlock(tint);
                    }
                }
                _studyAction.text = pipe ? "Reverse flow" : "Run at 60 m/s";
                _nextStudyUpdate = 0f;
                DismissHomePage();
                HideLoadPrompt();
                SetExampleView(pipe);
                PlaySimulation();
                ready = true;
            }
            finally
            {
                _startingStudy = false;
                _examples.SetEnabled(true);
                _homeGroupProjectActions.SetEnabled(true);
                _sampleStatus.style.display = ready ? DisplayStyle.None : DisplayStyle.Flex;
                if (!ready) _sampleStatus.text = "Could not start the sample. Check the model files and try again.";
            }
        }

        void SetExampleView(bool side)
        {
            if (_cameraController == null || !RuntimeModelLookup.TryGetRenderableBounds(out var bounds)) return;
            _sideView = side;
            _cameraController.SnapToView(side ? (_guidePipe != null ? "front" : "side") : "iso");
            _cameraController.FrameBounds(bounds, side ? 1.10f : 1.23f);
            _studyView.text = side ? "3D view" : "Side view";
        }

        void ChangeExampleCondition()
        {
            if (_exampleModel == null) return;
            if (_guidePipe != null)
            {
                var ports = _guidePipe.boundaryManager;
                if (ports == null || ports.OpeningCount != 2 || !ports.HasValidFlowAssignments()) return;
                bool firstInlet = ports.Assignments[0].type == BoundaryType.Inlet;
                ports.SetBoundaryType(0, firstInlet ? BoundaryType.Outlet : BoundaryType.Inlet);
                ports.SetBoundaryType(1, firstInlet ? BoundaryType.Inlet : BoundaryType.Outlet);
                _guidePipe.InvalidateBoundaryState();
            }
            else if (_guideWind != null)
            {
                float speed = _guideWind.settings.inletVelocity < 45f ? 60f : 30f;
                _guideWind.settings.fixedAirspeed = true;
                _guideWind.settings.inletVelocity = speed;
                _workspace.panel.visualTree.Q<Slider>("inlet-velocity-slider")?.SetValueWithoutNotify(speed);
                _guideWind.ResetSimulation();
            }
            PlaySimulation();
            _nextStudyUpdate = 0;
        }

        void RefreshStudyReadout()
        {
            if (_studyReadout == null || Time.unscaledTime < _nextStudyUpdate) return;
            _nextStudyUpdate = Time.unscaledTime + 0.25f;
            bool pipe = _guidePipe != null && _guidePipe.isActiveAndEnabled;
            bool wind = _guideWind != null && _guideWind.isActiveAndEnabled;
            bool rotor = _guideRotor != null && _guideRotor.isActiveAndEnabled;
            bool visible = !_hudHidden && !_startingStudy && !_isLoadingEnv &&
                (pipe || wind || rotor) && RuntimeModelLookup.GetLoadedModel() != null;
            _studyReadout.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _studyTools.style.display = visible && _exampleModel != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;
            bool paused = rotor ? _guideRotor.IsPaused : pipe ? _guidePipe.IsPaused : _guideWind.IsPaused;
            string state = paused ? "PAUSED" : "RUNNING";
            if (rotor)
            {
                _studyTitle.text = $"ROTOR   /   {state}   {_guideRotor.settings.angularVelocityRPM:F0} rpm   |   {_guideRotor.ShaftTurns:F2} rev";
                _studyValues.text = _guideRotor.MovingParts == 0 ? "No moving part. Enable Rotate with shaft in Model." : _guideRotor.TryGetDiagnostics(out var data)
                    ? $"Mean speed  {data.meanVelocity:F2} m/s     Pressure drop  {data.pressureDrop:F2} Pa"
                    : "Waiting for the first velocity field...";
                return;
            }
            if (pipe)
            {
                if (!_guidePipe.HasValidBoundaryAssignments()) state = "SETUP";
                else if (_guidePipe.PipeMaskFailed) state = "CHECK MESH";
                _studyTitle.text = $"{(_exampleModel != null ? "STRAIGHT PIPE" : "PIPE FLOW")}   /   {state}     Inlet  {_guidePipe.settings.inletVelocity:F1} m/s";
                _studyAction.SetEnabled(_guidePipe.HasValidBoundaryAssignments());
                if (_guidePipe.TryGetDiagnostics(out var d))
                {
                    float inlet = Mathf.Abs(d.flowRate);
                    string gap = inlet < 1e-6f ? "n/a" : $"{100f * Mathf.Abs(d.flowRate - d.outletFlowRate) / inlet:F1}%";
                    if (inlet >= 1e-6f && Mathf.Abs(d.flowRate - d.outletFlowRate) > inlet * 0.05f)
                        gap = $"<color=#ffad70>{gap}</color>";
                    _studyValues.text = $"In  {d.flowRate:F3} m³/s     Out  {d.outletFlowRate:F3} m³/s     Imbalance  {gap}";
                }
                else _studyValues.text = _guidePipe.PipeMaskFailed ? "Check pipe openings." : "Waiting for port measurements...";
            }
            else
            {
                float speed = _guideWind.settings.inletVelocity;
                _studyAction.SetEnabled(true);
                _studyAction.text = speed < 45f ? "Run at 60 m/s" : "Run at 30 m/s";
                _studyTitle.text = $"{(_exampleModel != null ? "OPEN WHEEL" : "WIND TUNNEL")}   /   {state}     Wind  {speed:F1} m/s  ({speed * 3.6f:F0} km/h)";
                var solver = _guideWind.navierStokesSolver;
                _studyValues.text = solver != null && solver.TryGetDiagnostics(out var d)
                    ? $"Peak speed  {d.maxVelocity:F1} m/s     Domain mean  {d.meanVelocity:F1} m/s"
                    : "Waiting for the first velocity field...";
            }
        }
    }
}
