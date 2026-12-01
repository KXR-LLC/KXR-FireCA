using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace FireCA
{
    /// <summary>
    /// The startup diagnostics of the player (docs/decisions.md, decision D43). The command line argument
    /// "-firecaDiag 1" writes one log line for each frame of the spin-up and for the first frames after it. The
    /// app waits for the GPU before each line, so the last line of the log shows the last work that the GPU
    /// finished. "-firecaDiag 2" also writes one line for each compute kernel of the first Wind steps. Other
    /// arguments turn parts of the app off, so a test can find the part that fails:
    /// "-spinUpStepsPerFrame N", "-windSolver 0", "-smoke 0", "-vegetation 0", and "-windParticles 0".
    /// </summary>
    public static class StartupDiagnostics
    {
        /// <summary>The count of kernel lines that level 2 writes.</summary>
        const int KernelLines = 400;
        /// <summary>The count of frames after the spin-up that the diagnostics follow.</summary>
        const int FramesAfterSpinUp = 900;

        public static int Level { get; private set; }
        public static bool Enabled => Level > 0;

        static bool _read, _spinUpSeen, _spinUpDone;
        static int _kernelLines, _framesAfter, _spinUpStepsPerFrame;
        static ComputeBuffer _probe;
        static readonly Stopwatch Watch = new Stopwatch();

        static bool Off(string flag) => CommandLine.Value(flag) == "0";

        static void Read()
        {
            if (_read) return;
            _read = true;
            int.TryParse(CommandLine.Value("-firecaDiag"), out int level);
            Level = Mathf.Clamp(level, 0, 2);
            int.TryParse(CommandLine.Value("-spinUpStepsPerFrame"), out _spinUpStepsPerFrame);
            _kernelLines = Level >= 2 ? KernelLines : 0;
        }

        /// <summary>Applies the arguments that the app owns. The app calls this in Awake.</summary>
        public static void ApplyAtAwake(FireCAApp app)
        {
            _read = false;
            _spinUpSeen = _spinUpDone = false;
            _framesAfter = 0;
            Read();
            if (Off("-windSolver")) app.WindSolverEnabled = false;
            if (Off("-smoke")) app.SmokeVisible = false;
            if (!Enabled) return;
            Debug.Log($"[FireCA diag] Level {Level}. GPU: {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, " +
                $"{SystemInfo.graphicsDeviceType}, driver {SystemInfo.graphicsDeviceVersion}. " +
                $"Arguments: {string.Join(" ", Environment.GetCommandLineArgs(), 1, Environment.GetCommandLineArgs().Length - 1)}");
        }

        /// <summary>Applies the arguments that other components own. The app calls this in Start.</summary>
        public static void ApplyAtStart()
        {
            Read();
            if (Off("-vegetation"))
            {
                var vegetation = UnityEngine.Object.FindFirstObjectByType<Vegetation>();
                if (vegetation != null) vegetation.Visible = false;
            }
            if (Off("-windParticles"))
            {
                var particles = UnityEngine.Object.FindFirstObjectByType<WindParticles>();
                if (particles != null) particles.Visible = false;
            }
        }

        /// <summary>Applies the arguments of the Step Scheduler. The app calls this after each Scenario load.</summary>
        public static void Configure(StepScheduler scheduler)
        {
            Read();
            if (_spinUpStepsPerFrame > 0) scheduler.SpinUpStepsPerFrame = Mathf.Clamp(_spinUpStepsPerFrame, 1, 60);
            if (Enabled) Debug.Log($"[FireCA diag] Scenario load done. Spin-up steps per frame: {scheduler.SpinUpStepsPerFrame}.");
        }

        // Waits until the GPU has run every pass that the app has sent. Returns the time of the wait, ms.
        static double WaitForGpu()
        {
            if (_probe == null) _probe = new ComputeBuffer(1, sizeof(uint));
            Watch.Restart();
            AsyncGPUReadback.Request(_probe).WaitForCompletion();
            return Watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>Level 2: one line after a compute kernel of the Wind Solver, for the first kernels of the run.</summary>
        public static void AfterKernel(string name, int groupsX, int groupsY, int groupsZ)
        {
            if (_kernelLines <= 0) return;
            _kernelLines--;
            double ms = WaitForGpu();
            Debug.Log($"[FireCA diag] Wind kernel {name} ({groupsX} x {groupsY} x {groupsZ} groups) done in {ms:F1} ms.");
        }

        /// <summary>One line for a frame. The app calls this in Update, after the Step Scheduler.</summary>
        public static void AfterSchedulerTick(FireCAApp app)
        {
            if (!Enabled || app.Scheduler == null || app.Wind == null) return;
            float frameMs = Time.unscaledDeltaTime * 1000f;
            if (app.Scheduler.SpinningUp || (_spinUpSeen && !_spinUpDone))
            {
                _spinUpSeen = true;
                double ms = WaitForGpu();
                Debug.Log($"[FireCA diag] Spin-up {app.Wind.SpinUpDone} of {app.Wind.SpinUpSteps} Wind steps. Last frame {frameMs:F0} ms. GPU wait {ms:F1} ms.");
                if (!app.Scheduler.SpinningUp)
                {
                    _spinUpDone = true;
                    Debug.Log("[FireCA diag] Spin-up done.");
                }
                return;
            }
            if (_framesAfter >= FramesAfterSpinUp) return;
            _framesAfter++;
            if (_framesAfter <= 20 || _framesAfter % 30 == 0 || frameMs > 250f)
            {
                double ms = WaitForGpu();
                Debug.Log($"[FireCA diag] Frame {_framesAfter} after the spin-up. Last frame {frameMs:F0} ms. GPU wait {ms:F1} ms.");
            }
            if (_framesAfter == FramesAfterSpinUp) Debug.Log("[FireCA diag] The diagnostics stop here. The startup is complete.");
        }

        /// <summary>Releases the buffer of the diagnostics.</summary>
        public static void Dispose()
        {
            _probe?.Release();
            _probe = null;
        }
    }
}
