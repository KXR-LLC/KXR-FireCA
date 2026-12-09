using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;

namespace FireCA
{
    /// <summary>
    /// The Step Scheduler: the CPU component that decides how many solver steps run in each frame.
    /// The order of the steps follows docs/00-overview.md, section "Frame Loop". M1 has no Wind Solver steps.
    /// </summary>
    public sealed class StepScheduler
    {
        /// <summary>The behavior pass runs on the full Fire Grid at least once per second of real time.</summary>
        public const float DefaultFullBehaviorIntervalS = 1f;
        /// <summary>The time between two behavior passes on the full Fire Grid, s of real time. The Probes lower the value.</summary>
        public float FullBehaviorIntervalS = DefaultFullBehaviorIntervalS;
        /// <summary>True when the last frame ran the behavior pass on the full Fire Grid.</summary>
        public bool FullBehaviorRanThisFrame { get; private set; }

        readonly SimClock _clock;
        readonly WeatherModel _weather;
        readonly WindSolver _wind;
        readonly SpreadSolver _spread;
        readonly List<ScenarioData.IgnitionData> _pendingIgnitions = new List<ScenarioData.IgnitionData>();
        readonly CustomSampler _fireSampler, _windSampler;
        readonly Recorder _fireRecorder, _windRecorder;
        int _windStepsLastFrame;
        long _windRateWindowStart;
        float _sinceFullBehavior;
        int _stepsLastFrame;
        float _rateWindow;
        long _rateWindowStart;

        /// <summary>
        /// The Sim Clock value at which the Step Scheduler pauses the Sim Clock, s. The prediction tool sets the value
        /// (docs/06-instruction-tools.md). Positive infinity means no pause.
        /// </summary>
        public double PauseAtSeconds = double.PositiveInfinity;
        /// <summary>
        /// A second pause time, s. The Baseline Run, the plan Score Card, and the tests set the value. The Sim Clock
        /// pauses at the lower of the two pause times.
        /// </summary>
        public double StopAtSeconds = double.PositiveInfinity;
        double PauseTime => System.Math.Min(PauseAtSeconds, StopAtSeconds);

        /// <summary>Raised when the Sim Clock pauses at PauseAtSeconds.</summary>
        public event System.Action PausedAtTarget;

        // ---- Lesson Mode (docs/06-instruction-tools.md, "Fixed schedule") ----

        /// <summary>When true, the Step Scheduler runs whole Ticks of a fixed schedule, so that a run is repeatable.</summary>
        public bool LessonMode;
        /// <summary>Fire steps per Tick. The size of a Fire step is dtWind over this value.</summary>
        public int LessonFireSteps = DefaultLessonFireSteps;
        /// <summary>The largest count of Ticks in one frame.</summary>
        public int LessonTickBudget = DefaultLessonTickBudget;
        public const int DefaultLessonFireSteps = 4;
        public const int DefaultLessonTickBudget = 4;
        /// <summary>The Weather Model updates once per this many Ticks.</summary>
        public const int WeatherTicks = 30;
        /// <summary>The number of the next Tick. Tick 0 is the first Tick after the spin-up.</summary>
        public long TickNumber { get; private set; }
        /// <summary>One Tick of the Sim Clock, s: dtWind.</summary>
        public double TickSeconds => _wind != null ? _wind.DtWind : 2.0;
        /// <summary>The app applies the actions of the Action Log and places the Wind Nest at the start of a Tick.</summary>
        public System.Action<long> TickStart;
        /// <summary>The Resource update and the firebrand update of docs/07-suppression-spotting.md run at the end of a Tick.</summary>
        public System.Action<long> TickEnd;
        /// <summary>
        /// The firebrand update with Lesson Mode off (decision D55). The Step Scheduler calls this once for each
        /// dtWind that the Sim Clock passes. The argument is the count of dtWind before the update.
        /// </summary>
        public System.Action<long> BrandUpdate;
        /// <summary>The most firebrand updates in one frame with Lesson Mode off. Above this count, the Step Scheduler skips updates.</summary>
        public const int BrandUpdateBudget = 32;
        /// <summary>The firebrand updates of the last frame with Lesson Mode off.</summary>
        public int BrandUpdatesThisFrame { get; private set; }
        long _brandTick;
        public int TicksThisFrame { get; private set; }
        double _tickDebt;

        // ---- the simulation time budget (docs/decisions.md, decision D44) ----

        public const float DefaultSimBudgetMs = 24f;
        public const float MinSimBudgetMs = 8f;
        public const float MaxSimBudgetMs = 100f;
        /// <summary>
        /// The GPU time that the solver steps of one frame can take, ms. The Step Scheduler runs fewer Ticks or
        /// Wind steps in a frame when the GPU needs longer for them, so a slow GPU keeps its frame rate and runs
        /// at a lower time scale.
        /// </summary>
        public float SimBudgetMs = DefaultSimBudgetMs;
        /// <summary>The measured time of one Tick of Lesson Mode, ms. 0 before the first measurement.</summary>
        public float TickMs { get; private set; }
        /// <summary>The measured time of one Wind step outside Lesson Mode, with the steps of the Wind Nest, ms. 0 before the first measurement.</summary>
        public float WindStepMs { get; private set; }
        /// <summary>True when the last frame ran fewer steps than the step budget because of the time budget.</summary>
        public bool TimeBudgetSpent { get; private set; }
        /// <summary>Outside Lesson Mode on a platform with no GPU timer, the Step Scheduler measures the time of a Wind step once per this many frames with Wind steps.</summary>
        public const int MeasureIntervalFrames = 90;
        float _credit;
        int _framesSinceMeasure = MeasureIntervalFrames;
        readonly System.Diagnostics.Stopwatch _stepWatch = new System.Diagnostics.Stopwatch();

        // The count of steps that the time budget allows in this frame. Each frame adds the budget to a credit, and
        // a step takes its measured time from the credit. A step that needs longer than the budget runs once per
        // some frames. Before the first measurement, the count is the step budget.
        int StepsInTimeBudget(float stepMs, int wanted, int stepBudget)
        {
            int most = System.Math.Min(wanted, stepBudget);
            TimeBudgetSpent = false;
            if (most <= 0) return 0;
            if (stepMs <= 0f) return most;
            float budget = Mathf.Clamp(SimBudgetMs, MinSimBudgetMs, MaxSimBudgetMs);
            _credit = Mathf.Min(_credit + budget, Mathf.Max(budget, stepMs));
            int steps = Mathf.Min(most, Mathf.FloorToInt(_credit / stepMs + 1.0e-4f));
            _credit -= steps * stepMs;
            TimeBudgetSpent = steps < most;
            return steps;
        }

        static float Smooth(float old, float value) => old <= 0f ? value : Mathf.Lerp(old, value, 0.2f);

        // ---- the time budget of the spin-up and the slow GPU notice (docs/decisions.md, decision D46) ----

        /// <summary>
        /// The GPU time that the Wind steps of one spin-up frame can take, ms. Windows resets a GPU driver that
        /// does not answer for about 2 seconds, so the GPU work of one frame must stay far below that time.
        /// </summary>
        public const float SpinUpBudgetMs = 250f;
        /// <summary>The Control Panel shows the slow GPU notice when one Wind step or one Tick needs longer than this time, ms.</summary>
        public const float SlowGpuStepMs = 100f;
        /// <summary>The measured time of one Wind step of the spin-up, ms. 0 before the first measurement.</summary>
        public float SpinUpStepMs { get; private set; }
        /// <summary>The time of one step that the slow GPU notice uses, ms: the Wind step of the spin-up, then the Tick or the Wind step of the run.</summary>
        public float SlowGpuMs
        {
            get
            {
                if (SpinningUp) return SpinUpStepMs;
                float run = LessonMode ? TickMs : WindStepMs;
                return run > 0f ? run : SpinUpStepMs;
            }
        }
        /// <summary>True when the GPU needs so long for one step that the app is slow. A laptop on a weak power supply is one cause.</summary>
        public bool SlowGpu => SlowGpuMs > SlowGpuStepMs;

        /// <summary>The count of Wind steps for one spin-up frame: 1 before the first measurement, then the steps that fit in the spin-up budget.</summary>
        public static int SpinUpStepsFor(float stepMs, int stepsPerFrame)
        {
            if (stepsPerFrame <= 1 || stepMs <= 0f) return 1;
            return Mathf.Clamp(Mathf.FloorToInt(SpinUpBudgetMs / stepMs), 1, stepsPerFrame);
        }

        /// <summary>Runs one Tick of the fixed schedule.</summary>
        public void RunTick()
        {
            double dt = TickSeconds;
            double time = TickNumber * dt;
            // 1. The actions of the Action Log with the number of the Tick, and the Scenario ignitions that are due.
            TickStart?.Invoke(TickNumber);
            for (int i = _pendingIgnitions.Count - 1; i >= 0; i--)
            {
                var ignition = _pendingIgnitions[i];
                double at = ignition.hour * 3600.0;
                if (at > time) continue;
                _spread.Ignite(new Vector2(ignition.xM, ignition.zM), ignition.radiusM, at);
                _pendingIgnitions.RemoveAt(i);
                IgnitionApplied?.Invoke();
            }
            // 2. One Wind step. The Wind Solver runs the steps of a placed Wind Nest.
            if (_wind != null && _wind.Enabled) _wind.Step();
            // 3. The Weather Model update, once per 30 Ticks, and after a change of a manual weather value.
            if (TickNumber % WeatherTicks == 0 || _weather.Dirty)
            {
                if (_weather.Update(time)) _spread.RunBehavior(true);
            }
            // 4. The Fire steps of a fixed size.
            float fireDt = (float)(dt / LessonFireSteps);
            for (int s = 0; s < LessonFireSteps; s++) _spread.StepFixed(fireDt);
            // 5. The Resource update and the firebrand update.
            TickEnd?.Invoke(TickNumber);
            // 6. The Sim Clock.
            TickNumber++;
            _spread.SetFireTime(TickNumber * dt);
            _clock.Advance(TickNumber * dt, 0f);
        }

        /// <summary>Raised in a Tick after a Scenario ignition. The app places the Wind Nest.</summary>
        public System.Action IgnitionApplied;

        void ClearReachedPauseTimes()
        {
            if (_clock.Seconds >= PauseAtSeconds - 1.0e-6) PauseAtSeconds = double.PositiveInfinity;
            if (_clock.Seconds >= StopAtSeconds - 1.0e-6) StopAtSeconds = double.PositiveInfinity;
        }

        /// <summary>The state of the Step Scheduler that a Snapshot holds.</summary>
        public struct State
        {
            public long Tick;
            public ScenarioData.IgnitionData[] PendingIgnitions;
        }

        public State CaptureState() => new State { Tick = TickNumber, PendingIgnitions = _pendingIgnitions.ToArray() };

        public void RestoreState(in State state)
        {
            TickNumber = state.Tick;
            _tickDebt = 0.0;
            _pendingIgnitions.Clear();
            _pendingIgnitions.AddRange(state.PendingIgnitions);
            _clock.SetSeconds(TickNumber * TickSeconds);
        }

        // The frame of Lesson Mode: whole Ticks only, up to the budget.
        void TickLesson(float frameSeconds)
        {
            double dt = TickSeconds;
            if (_clock.Playing) _tickDebt += frameSeconds * (double)_clock.TimeScale;
            else _tickDebt = 0.0;
            // The Sim Clock does not pass the pause time.
            double room = PauseTime - _clock.Seconds;
            int allowed = double.IsPositiveInfinity(room) ? LessonTickBudget : (int)System.Math.Min(LessonTickBudget, System.Math.Ceiling(room / dt - 1.0e-9));
            int ticks = 0;
            // The time budget: the Ticks of this frame, from the measured time of one Tick.
            int wanted = _clock.Playing ? (int)System.Math.Min(allowed, System.Math.Floor(_tickDebt / dt + 1.0e-9)) : 0;
            int inBudget = StepsInTimeBudget(TickMs, wanted, LessonTickBudget);
            // The GPU finishes the display of the last frame first, so the measurement holds the Ticks only.
            if (inBudget > 0) _spread.WaitForGpu();
            _stepWatch.Restart();
            _windSampler.Begin();
            _fireSampler.Begin();
            while (_clock.Playing && _tickDebt >= dt && ticks < inBudget)
            {
                RunTick();
                _tickDebt -= dt;
                ticks++;
            }
            _fireSampler.End();
            _windSampler.End();
            if (ticks > 0)
            {
                _spread.WaitForGpu();
                TickMs = Smooth(TickMs, (float)_stepWatch.Elapsed.TotalMilliseconds / ticks);
            }
            // A frame that spends a budget drops the rest of its time, so the debt does not grow.
            if (ticks >= LessonTickBudget || TimeBudgetSpent) _tickDebt = System.Math.Min(_tickDebt, dt);
            TicksThisFrame = ticks;
            WindStepsThisFrame = _wind != null && _wind.Enabled ? ticks : 0;
            FireStepsThisFrame = ticks * LessonFireSteps;
            // The sampler times hold both solvers in Lesson Mode, so the Stats HUD shows no time per step.
            _windStepsLastFrame = 0;
            _stepsLastFrame = 0;
            WindBudgetSpent = FireBudgetSpent = (ticks >= LessonTickBudget || TimeBudgetSpent) && _clock.Playing;
            _clock.Advance(_clock.Seconds, frameSeconds, ticks * dt);

            if (_clock.Playing && _clock.Seconds >= PauseTime - 1.0e-6)
            {
                _clock.Playing = false;
                ClearReachedPauseTimes();
                PausedAtTarget?.Invoke();
            }

            // The behavior pass on the full Fire Grid keeps the Overlays and the Probes up to date. The pass does
            // not change the fire: each Fire step computes the behavior of the active blocks again.
            _sinceFullBehavior += frameSeconds;
            FullBehaviorRanThisFrame = _sinceFullBehavior >= FullBehaviorIntervalS;
            if (FullBehaviorRanThisFrame)
            {
                _spread.RunBehavior(true);
                _sinceFullBehavior = 0f;
            }
            UpdateRates(frameSeconds);
        }

        /// <summary>The largest count of Fire steps in one frame.</summary>
        public int FireStepBudget = 8;
        /// <summary>The largest count of Wind steps in one frame.</summary>
        public int WindStepBudget = 4;
        /// <summary>The largest count of spin-up Wind steps in one frame, before the Sim Clock starts. The spin-up budget can lower the count.</summary>
        public int SpinUpStepsPerFrame = 6;

        public int WindStepsThisFrame { get; private set; }
        public float WindStepsPerSecond { get; private set; }
        /// <summary>GPU time of one Wind step, ms. The value is 0 when the platform gives no GPU timing.</summary>
        public float WindStepGpuMs { get; private set; }
        /// <summary>True when the last frame spent the Wind step budget.</summary>
        public bool WindBudgetSpent { get; private set; }
        /// <summary>
        /// Fire and wind cell updates per second. The value counts each Fire Grid cell once per Fire step and
        /// each Wind Grid cell once per pressure iteration.
        /// </summary>
        public double CellUpdatesPerSecond { get; private set; }

        /// <summary>True while the Wind Solver spin-up runs. The Sim Clock does not start before the spin-up ends.</summary>
        public bool SpinningUp => _wind != null && _wind.Enabled && !_wind.SpunUp;

        public int FireStepsThisFrame { get; private set; }
        public float FireStepsPerSecond { get; private set; }
        /// <summary>GPU time of one Fire step, ms. The value is 0 when the platform gives no GPU timing.</summary>
        public float FireStepGpuMs { get; private set; }
        /// <summary>True when the last frame spent the Fire step budget.</summary>
        public bool FireBudgetSpent { get; private set; }

        readonly long _gridFireCells, _gridWindCells;

        public StepScheduler(SimClock clock, WeatherModel weather, WindSolver wind, SpreadSolver spread, ScenarioData data, GridSpec grid)
        {
            _clock = clock;
            _weather = weather;
            _wind = wind;
            _gridFireCells = grid.FireCellTotal;
            _gridWindCells = grid.WindCellTotal;
            _windSampler = CustomSampler.Create("FireCA Wind Steps", true);
            _windRecorder = _windSampler.GetRecorder();
            _windRecorder.enabled = true;
            _spread = spread;
            if (data.ignitions != null) _pendingIgnitions.AddRange(data.ignitions);
            _fireSampler = CustomSampler.Create("FireCA Fire Steps", true);
            _fireRecorder = _fireSampler.GetRecorder();
            _fireRecorder.enabled = true;
        }

        /// <summary>Runs the simulation part of one frame.</summary>
        public void Tick(float frameSeconds)
        {
            // GPU time of the Fire steps of the last frame.
            if (_stepsLastFrame > 0 && _fireRecorder.isValid && _fireRecorder.gpuElapsedNanoseconds > 20000L * _stepsLastFrame)
            {
                float ms = _fireRecorder.gpuElapsedNanoseconds / 1.0e6f / _stepsLastFrame;
                FireStepGpuMs = FireStepGpuMs <= 0f ? ms : Mathf.Lerp(FireStepGpuMs, ms, 0.1f);
            }

            if (_windStepsLastFrame > 0 && _windRecorder.isValid && _windRecorder.gpuElapsedNanoseconds > 500000L * _windStepsLastFrame)
            {
                float ms = _windRecorder.gpuElapsedNanoseconds / 1.0e6f / _windStepsLastFrame;
                WindStepGpuMs = WindStepGpuMs <= 0f ? ms : Mathf.Lerp(WindStepGpuMs, ms, 0.1f);
            }

            // Spin-up: the Wind Solver runs spinUpSteps Wind steps before the Sim Clock starts.
            if (SpinningUp)
            {
                // The spin-up has a time budget (decision D46). The GPU finishes the work of the last frame first,
                // so the measurement holds the Wind steps only. The first frame runs one step, because the time
                // of a step is not known yet.
                int spinSteps = SpinUpStepsFor(SpinUpStepMs, SpinUpStepsPerFrame);
                _spread.WaitForGpu();
                _stepWatch.Restart();
                _windSampler.Begin();
                int spin = 0;
                for (; spin < spinSteps && !_wind.SpunUp; spin++) _wind.SpinUpStep();
                _windSampler.End();
                if (spin > 0)
                {
                    _spread.WaitForGpu();
                    SpinUpStepMs = (float)_stepWatch.Elapsed.TotalMilliseconds / spin;
                    // The run starts from the time of a spin-up step, so the first frames of the run do not
                    // hold a full step budget on a slow GPU.
                    if (_wind.SpunUp)
                    {
                        if (TickMs <= 0f) TickMs = SpinUpStepMs;
                        if (WindStepMs <= 0f) WindStepMs = SpinUpStepMs;
                    }
                }
                _windStepsLastFrame = spin;
                WindStepsThisFrame = spin;
                FireStepsThisFrame = 0;
                _stepsLastFrame = 0;
                FullBehaviorRanThisFrame = _wind.SpunUp;
                if (_wind.SpunUp) _spread.RunBehavior(true);
                _clock.Advance(_clock.Seconds, frameSeconds);
                UpdateRates(frameSeconds);
                return;
            }

            if (LessonMode)
            {
                TickLesson(frameSeconds);
                return;
            }

            // 1. Target Sim Clock advance.
            double target = _clock.Seconds + (_clock.Playing ? frameSeconds * (double)_clock.TimeScale : 0.0);
            // The Sim Clock does not pass the pause time.
            bool pauseDue = _clock.Playing && target >= PauseTime;
            if (pauseDue) target = System.Math.Max(_clock.Seconds, PauseTime);

            // 2. Wind steps, until the wind time reaches the target or the budget is spent.
            int windSteps = 0;
            if (_wind != null && _wind.Enabled)
            {
                // The time budget: the Wind steps of this frame, from the measured time of one Wind step.
                int wanted = (int)System.Math.Min(WindStepBudget, System.Math.Ceiling((target - _wind.WindTime) / _wind.DtWind - 1.0e-9));
                int inBudget = StepsInTimeBudget(WindStepMs, wanted, WindStepBudget);
                // The time of one Wind step comes from the GPU timer of the platform. On a platform with no GPU
                // timer, the Step Scheduler waits for the GPU before and after the Wind steps once per some frames
                // and takes the time. The other frames do not wait.
                if (WindStepGpuMs > 0f) WindStepMs = WindStepGpuMs;
                bool measure = WindStepGpuMs <= 0f && inBudget > 0 && ++_framesSinceMeasure >= MeasureIntervalFrames;
                if (measure)
                {
                    _spread.WaitForGpu();
                    _stepWatch.Restart();
                }
                _windSampler.Begin();
                while (_wind.WindTime < target && windSteps < inBudget)
                {
                    _wind.Step();
                    windSteps++;
                }
                _windSampler.End();
                if (measure && windSteps > 0)
                {
                    _spread.WaitForGpu();
                    WindStepMs = Smooth(WindStepMs, (float)_stepWatch.Elapsed.TotalMilliseconds / windSteps);
                    _framesSinceMeasure = 0;
                }
                // 3. If the budget is spent, the Sim Clock stops at the wind time.
                WindBudgetSpent = _wind.WindTime < target;
                if (WindBudgetSpent) target = _wind.WindTime;
            }
            WindStepsThisFrame = windSteps;
            _windStepsLastFrame = windSteps;

            // 4. Weather Model update, once per 60 simulated seconds.
            bool weatherChanged = _weather.Update(_clock.Seconds);

            // Scenario ignitions that are due.
            for (int i = _pendingIgnitions.Count - 1; i >= 0; i--)
            {
                var ignition = _pendingIgnitions[i];
                double time = ignition.hour * 3600.0;
                if (time > _clock.Seconds) continue;
                _spread.Ignite(new Vector2(ignition.xM, ignition.zM), ignition.radiusM, time);
                _pendingIgnitions.RemoveAt(i);
            }

            _sinceFullBehavior += frameSeconds;
            FullBehaviorRanThisFrame = weatherChanged || _sinceFullBehavior >= FullBehaviorIntervalS;
            if (FullBehaviorRanThisFrame)
            {
                _spread.RunBehavior(true);
                _sinceFullBehavior = 0f;
            }

            // 5. Fire steps, until the fire time reaches the target or the budget is spent.
            int steps = 0;
            _fireSampler.Begin();
            while (_spread.FireTime < target && steps < FireStepBudget)
            {
                if (!_spread.Step())
                {
                    _spread.SetFireTime(target);
                    break;
                }
                steps++;
            }
            _fireSampler.End();

            // 6. If the budget is spent, the Sim Clock stops at the fire time.
            FireBudgetSpent = _spread.FireTime < target;
            if (FireBudgetSpent) target = _spread.FireTime;

            // The firebrand updates: one for each dtWind that the fire time passed (decision D55). A frame that
            // passes more than BrandUpdateBudget steps of dtWind skips the oldest updates, so the frame time has a limit.
            int brandUpdates = 0;
            if (BrandUpdate != null)
            {
                double dt = TickSeconds;
                long due = (long)System.Math.Floor(target / dt + 1.0e-9);
                if (_brandTick > due) _brandTick = due;
                if (due - _brandTick > BrandUpdateBudget) _brandTick = due - BrandUpdateBudget;
                for (; _brandTick < due; _brandTick++, brandUpdates++) BrandUpdate(_brandTick);
            }
            BrandUpdatesThisFrame = brandUpdates;

            // 7. Set the Sim Clock.
            _clock.Advance(target, frameSeconds);
            if (pauseDue && _clock.Seconds >= PauseTime - 1.0e-6)
            {
                _clock.Playing = false;
                ClearReachedPauseTimes();
                PausedAtTarget?.Invoke();
            }

            FireStepsThisFrame = steps;
            _stepsLastFrame = steps;
            UpdateRates(frameSeconds);
        }

        void UpdateRates(float frameSeconds)
        {
            _rateWindow += frameSeconds;
            if (_rateWindow >= 0.5f)
            {
                FireStepsPerSecond = (_spread.StepCount - _rateWindowStart) / _rateWindow;
                _rateWindowStart = _spread.StepCount;
                double windUpdates = 0.0;
                if (_wind != null)
                {
                    // The spin-up steps count as Wind steps for the rates.
                    long windTotal = _wind.StepCount + _wind.SpinUpDone;
                    WindStepsPerSecond = (windTotal - _windRateWindowStart) / _rateWindow;
                    _windRateWindowStart = windTotal;
                    windUpdates = WindStepsPerSecond * (double)_gridWindCells * _wind.PressureIterations;
                }
                CellUpdatesPerSecond = FireStepsPerSecond * (double)_gridFireCells + windUpdates;
                _rateWindow = 0f;
            }
        }
    }
}
