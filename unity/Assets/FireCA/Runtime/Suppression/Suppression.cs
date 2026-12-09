using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCA
{
    public enum ResourceType { HandCrewType1, HandCrewType2, Dozer, AirTanker, Helicopter }
    public enum ResourceState { NotPlaced, Idle, Traveling, Building, BurningOut, Inbound, StoppedFireClose, TooSteep, Overrun }
    public enum OrderKind { Move, BuildFireline, BurnOut, Drop }

    /// <summary>An Annotation that tells one Resource what to do and where (docs/07-suppression-spotting.md).</summary>
    public sealed class Order
    {
        public int Id;
        public OrderKind Kind;
        /// <summary>The line of the Order, as world positions (X, Z). A Drop has its start point and a point in its direction.</summary>
        public List<Vector2> Points = new List<Vector2>();
        public int CoverageLevel;
        /// <summary>The Sim Clock value at which the user gave the Order, s.</summary>
        public double IssuedS;
        /// <summary>The Sim Clock value at which a Drop lands, s. NaN until the aircraft starts the Order.</summary>
        public double LandS = double.NaN;
        /// <summary>False while the Resource travels to the first point of the line.</summary>
        public bool ReachedStart;
        /// <summary>The index of the point that the Resource moves to.</summary>
        public int Next = 1;
        /// <summary>The surface length of the line and the length that the Resource has finished, m.</summary>
        public double TotalM, DoneM;

        public Order Clone()
        {
            var copy = (Order)MemberwiseClone();
            copy.Points = new List<Vector2>(Points);
            return copy;
        }
    }

    /// <summary>One unit that does suppression work: a hand crew, a dozer, an air tanker, or a helicopter.</summary>
    public sealed class Resource
    {
        public int Index;
        public ResourceType Type;
        public string Name, Code;
        public ResourceState State = ResourceState.NotPlaced;
        public bool Placed;
        /// <summary>The world position of a ground Resource, m.</summary>
        public double X, Z;
        public List<Order> Queue = new List<Order>();
        /// <summary>The Sim Clock value of the last Drop, s. NaN before the first Drop.</summary>
        public double LastDropS = double.NaN;
        public int Drops;
        /// <summary>The surface length of the Fireline that the Resource has built, m.</summary>
        public double LineM;
        /// <summary>A short text for the Resource Panel, for example "Blocked by water".</summary>
        public string Note = "";
        internal int LastCellI, LastCellJ;
        internal bool HasLastCell;
        /// <summary>Until this Sim Clock value, the fire of the own Burnout does not stop the crew, s.</summary>
        public double BurnoutUntilS = double.NegativeInfinity;

        public bool IsAircraft => Type == ResourceType.AirTanker || Type == ResourceType.Helicopter;
        public bool IsGround => !IsAircraft;
        public bool IsHandCrew => Type == ResourceType.HandCrewType1 || Type == ResourceType.HandCrewType2;
        public Vector2 Position => new Vector2((float)X, (float)Z);

        public Resource Clone()
        {
            var copy = (Resource)MemberwiseClone();
            copy.Queue = new List<Order>(Queue.Count);
            foreach (Order o in Queue) copy.Queue.Add(o.Clone());
            return copy;
        }

        public static string StateName(ResourceState state)
        {
            switch (state)
            {
                case ResourceState.NotPlaced: return "Not placed";
                case ResourceState.BurningOut: return "Burning out";
                case ResourceState.StoppedFireClose: return "Stopped: fire close";
                case ResourceState.TooSteep: return "Too steep";
                default: return state.ToString();
            }
        }
    }

    /// <summary>The times that the Order tool shows for a line, from the tables of docs/07-suppression-spotting.md.</summary>
    public struct OrderEstimate
    {
        /// <summary>The horizontal length and the surface length of the line, m.</summary>
        public double LengthM, SurfaceM;
        /// <summary>The time of the Orders before this one, the travel time to the start, and the work time, s.</summary>
        public double QueueS, TravelS, WorkS;
        /// <summary>The Sim Clock value at which the Order will be complete, s.</summary>
        public double CompleteS;
        /// <summary>False when the Resource cannot finish the line: a slope that is too steep, or water.</summary>
        public bool Possible;
    }

    /// <summary>The rows of the plan Score Card.</summary>
    public struct PlanScore
    {
        public double BurnedHa, BaselineHa, SavedHa, SavedPct;
        public double HandLineM, DozerLineM, BreachedM;
        public int RetardantDrops, WaterDrops, SpotFires, Overrun;
        public bool HasBaseline;
        public double EndClockS;
    }

    /// <summary>One Drop for the display: the swath and the real time of the landing.</summary>
    public struct DropEffect
    {
        public Vector2 Start, Direction;
        public float LengthM, WidthM, RealTime;
        public bool Water;
    }

    /// <summary>
    /// The Resources, their Orders, and the Resource update (docs/07-suppression-spotting.md). The Resource update
    /// runs at the end of each Tick of Lesson Mode and writes the Treatment.
    /// </summary>
    [DefaultExecutionOrder(-25)]
    public sealed class Suppression : MonoBehaviour
    {
        public const int MaxResources = 16;
        const int CellBufferSize = 4096;
        const double StepM = 2.0;
        /// <summary>The water decays once per this many Ticks (docs/decisions.md, decision D39).</summary>
        public const int WaterDecayTicks = 30;

        [SerializeField] ComputeShader suppressionCompute;
        [SerializeField] SuppressionSettings settings;
        public ComputeShader SuppressionCompute { get => suppressionCompute; set => suppressionCompute = value; }
        public SuppressionSettings Settings
        {
            get { if (settings == null) settings = ScriptableObject.CreateInstance<SuppressionSettings>(); return settings; }
            set => settings = value;
        }

        FireCAApp _app;
        Snapshots _snapshots;
        ComputeBuffer _cellBuffer, _senseBuffer, _countBuffer;
        int _writeCells, _drop, _waterDecay, _sense, _count;
        readonly List<Resource> _resources = new List<Resource>();
        readonly List<Vector4> _pendingCells = new List<Vector4>();
        readonly List<Vector2> _burnPoints = new List<Vector2>();
        readonly List<DropEffect> _dropEffects = new List<DropEffect>();
        readonly Vector4[] _sensePoints = new Vector4[MaxResources];
        readonly Vector4[] _senseResult = new Vector4[MaxResources];
        int _nextOrderId = 1;
        long _waterTicksLeft;
        bool _off;
        int _retardantDrops, _waterDrops;

        public IReadOnlyList<Resource> Resources => _resources;
        /// <summary>The Drops of the last 10 seconds of real time, for the display.</summary>
        public IReadOnlyList<DropEffect> DropEffects => _dropEffects;
        /// <summary>True while the Resources are off: during a Baseline Run.</summary>
        public bool Off => _off;
        /// <summary>The count of spot fires. Milestone M14 sets the value.</summary>
        public int SpotFires { get; set; }
        /// <summary>Raised after a change of a Resource or of an Order.</summary>
        public event Action Changed;
        public SuppressionUi Ui { get; private set; }

        void Start()
        {
            _app = FireCAApp.Instance;
            _snapshots = FindFirstObjectByType<Snapshots>();
            Firebrands = FindFirstObjectByType<Firebrands>();
            if (suppressionCompute != null)
            {
                _cellBuffer = new ComputeBuffer(CellBufferSize, 4 * sizeof(int), ComputeBufferType.Structured);
                _senseBuffer = new ComputeBuffer(MaxResources, 4 * sizeof(float), ComputeBufferType.Structured);
                _countBuffer = new ComputeBuffer(8, sizeof(uint), ComputeBufferType.Structured);
                _writeCells = suppressionCompute.FindKernel("WriteCellsKernel");
                _drop = suppressionCompute.FindKernel("DropKernel");
                _waterDecay = suppressionCompute.FindKernel("WaterDecayKernel");
                _sense = suppressionCompute.FindKernel("SenseKernel");
                _count = suppressionCompute.FindKernel("CountKernel");
            }
            if (_app != null)
            {
                _app.ScenarioChanged += OnScenarioChanged;
                _app.ApplyOtherAction = ApplyAction;
            }
            if (_snapshots != null)
            {
                // A Snapshot holds the Treatment and the Resource states.
                if (!_snapshots.ExtraTextures.Contains(SimTextures.Treatment)) _snapshots.ExtraTextures.Add(SimTextures.Treatment);
                _snapshots.Capturing += OnCapture;
                _snapshots.Restoring += OnRestore;
                _snapshots.BaselineStarting += OnBaselineStarting;
                _snapshots.GhostKept += OnGhostKept;
            }
            Ui = new SuppressionUi(this, _app);
            OnScenarioChanged();
        }

        void OnDestroy()
        {
            if (_app != null) _app.ScenarioChanged -= OnScenarioChanged;
            if (_snapshots != null)
            {
                _snapshots.Capturing -= OnCapture;
                _snapshots.Restoring -= OnRestore;
                _snapshots.BaselineStarting -= OnBaselineStarting;
                _snapshots.GhostKept -= OnGhostKept;
            }
            _cellBuffer?.Release();
            _senseBuffer?.Release();
            _countBuffer?.Release();
        }

        // A Scenario load makes the Resources of the Scenario. No Resource is placed.
        void OnScenarioChanged()
        {
            if (_app == null || _app.Scenario == null || _app.Scheduler == null) return;
            _app.Scheduler.TickEnd = OnTickEnd;
            // With Lesson Mode off, the Step Scheduler runs the firebrand update alone (decision D55).
            _app.Scheduler.BrandUpdate = tick => { if (Firebrands != null) Firebrands.OnTickEnd(tick); };
            _resources.Clear();
            ScenarioData.ResourcesData data = _app.Scenario.Data.resources ?? new ScenarioData.ResourcesData();
            Add(ResourceType.HandCrewType1, data.handCrewType1, "Hand crew, Type 1", "H1");
            Add(ResourceType.HandCrewType2, data.handCrewType2, "Hand crew, Type 2", "H2");
            Add(ResourceType.Dozer, data.dozer, "Dozer", "DZ");
            Add(ResourceType.AirTanker, data.airTanker, "Air tanker", "AT");
            Add(ResourceType.Helicopter, data.helicopter, "Helicopter", "HE");
            _pendingCells.Clear();
            _burnPoints.Clear();
            _dropEffects.Clear();
            _waterTicksLeft = 0;
            _retardantDrops = _waterDrops = 0;
            SpotFires = 0;
            _off = false;
            _nextOrderId = 1;
            FuelBreakCount = 0;
            ApplySettings();
            Ui?.OnScenarioChanged();
            Changed?.Invoke();
        }

        void Add(ResourceType type, int count, string name, string code)
        {
            for (int k = 0; k < count && _resources.Count < MaxResources; k++)
            {
                var r = new Resource { Index = _resources.Count, Type = type, Name = count > 1 ? $"{name}, {k + 1}" : name, Code = code };
                // An aircraft has no place on the ground.
                if (r.IsAircraft) { r.Placed = true; r.State = ResourceState.Idle; }
                _resources.Add(r);
            }
        }

        void ApplySettings()
        {
            if (_app == null || _app.Spread == null) return;
            _app.Spread.RetardantStrength = Settings.retardantStrength;
            _app.Spread.WaterStrength = Settings.waterStrength;
            _app.Spread.HoldLimitsM = new Vector3(Settings.handLineHoldM, Settings.dozerLineHoldM, Settings.retardantHoldM);
        }

        void Notify() => Changed?.Invoke();

        float Elevation(double x, double z) => _app.SampleElevation((float)x, (float)z);

        int FuelAt(double x, double z)
        {
            ScenarioFiles s = _app.Scenario;
            int n = s.Grid.FireCells;
            int i = Mathf.Clamp((int)Math.Floor(x / GridSpec.FireCellSizeM), 0, n - 1), j = Mathf.Clamp((int)Math.Floor(z / GridSpec.FireCellSizeM), 0, n - 1);
            return s.Fuel[j * n + i];
        }

        // ---- Orders ----

        /// <summary>
        /// Places a ground Resource, at no cost of time. The user places each ground Resource once. After the
        /// placement, the Resource moves only by travel.
        /// </summary>
        public bool Place(Resource r, Vector2 world)
        {
            if (r == null || !r.IsGround || r.Placed || _app == null || _app.Scenario == null) return false;
            if (FuelAt(world.x, world.y) == FuelCodes.Water) return false;
            r.X = world.x;
            r.Z = world.y;
            r.Placed = true;
            r.State = ResourceState.Idle;
            r.HasLastCell = false;
            _app.RecordAction(LessonAction.OrderPlace, r.Index, new[] { world.x, world.y });
            Notify();
            return true;
        }

        /// <summary>True when a Resource type can do an Order kind.</summary>
        public static bool CanDo(ResourceType type, OrderKind kind)
        {
            bool aircraft = type == ResourceType.AirTanker || type == ResourceType.Helicopter;
            if (kind == OrderKind.Drop) return aircraft;
            if (aircraft) return false;
            return kind != OrderKind.BurnOut || type != ResourceType.Dozer;
        }

        /// <summary>Adds an Order to the end of the queue of a Resource. Returns null when the Resource cannot take the Order.</summary>
        public Order AddOrder(Resource r, OrderKind kind, IReadOnlyList<Vector2> points, int coverageLevel = 0)
        {
            if (r == null || points == null || points.Count < 2 || !CanDo(r.Type, kind) || !r.Placed || r.State == ResourceState.Overrun) return null;
            if (kind == OrderKind.Drop && Array.IndexOf(SuppressionTables.CoverageLevels, coverageLevel) < 0) return null;
            var order = new Order { Id = _nextOrderId++, Kind = kind, Points = new List<Vector2>(points), CoverageLevel = coverageLevel, IssuedS = _app.Clock.Seconds };
            if (kind != OrderKind.Drop) order.TotalM = SurfaceLength(order.Points);
            r.Queue.Add(order);
            var flat = new float[points.Count * 2];
            for (int k = 0; k < points.Count; k++) { flat[2 * k] = points[k].x; flat[2 * k + 1] = points[k].y; }
            string action = kind == OrderKind.Move ? LessonAction.OrderMove : kind == OrderKind.BuildFireline ? LessonAction.OrderFireline
                : kind == OrderKind.BurnOut ? LessonAction.OrderBurnOut : LessonAction.OrderDrop;
            _app.RecordAction(action, r.Index, flat, coverageLevel);
            Notify();
            return order;
        }

        /// <summary>Cancels an Order that the Resource has not finished.</summary>
        public bool Cancel(Resource r, int orderId)
        {
            if (r == null) return false;
            int index = r.Queue.FindIndex(o => o.Id == orderId);
            if (index < 0) return false;
            r.Queue.RemoveAt(index);
            if (r.Queue.Count == 0 && r.Placed && r.State != ResourceState.Overrun) r.State = ResourceState.Idle;
            r.HasLastCell = false;
            _app.RecordAction(LessonAction.OrderCancel, r.Index, null, orderId);
            Notify();
            return true;
        }

        /// <summary>Sets every channel of the Treatment to 0. Clear Fire does not clear the Treatment.</summary>
        public void ClearTreatment()
        {
            if (_app == null || _app.Spread == null) return;
            _app.Spread.ClearTreatment();
            _waterTicksLeft = 0;
            _app.RecordAction(LessonAction.ClearTreatment);
            Notify();
        }

        // Applies an Order of a replayed Action Log.
        bool ApplyAction(LessonAction a)
        {
            Resource r = a.r >= 0 && a.r < _resources.Count ? _resources[a.r] : null;
            var points = new List<Vector2>();
            if (a.p != null) for (int k = 0; k + 1 < a.p.Length; k += 2) points.Add(new Vector2(a.p[k], a.p[k + 1]));
            switch (a.kind)
            {
                case LessonAction.OrderPlace: if (points.Count > 0) Place(r, points[0]); return true;
                case LessonAction.OrderMove: AddOrder(r, OrderKind.Move, points); return true;
                case LessonAction.OrderFireline: AddOrder(r, OrderKind.BuildFireline, points); return true;
                case LessonAction.OrderBurnOut: AddOrder(r, OrderKind.BurnOut, points); return true;
                case LessonAction.OrderDrop: AddOrder(r, OrderKind.Drop, points, Mathf.RoundToInt(a.a)); return true;
                case LessonAction.OrderCancel: Cancel(r, Mathf.RoundToInt(a.a)); return true;
                case LessonAction.ClearTreatment: ClearTreatment(); return true;
                case LessonAction.FuelBreak: BuildFuelBreak(points); return true;
                default: return false;
            }
        }

        // ---- the movement of a ground Resource ----

        enum MoveMode { Travel, Build, BurnOut }

        double SurfaceLength(IReadOnlyList<Vector2> points)
        {
            Measure.Line(points, (x, z) => _app.SampleElevation(x, z), out _, out double surface, out _);
            return surface;
        }

        // The rate of a Resource for one step of 2 m, m/s along the surface. 0 when the Resource cannot move.
        double Rate(Resource r, MoveMode mode, int fuelHere, double slopePct, double rise, out bool building)
        {
            SuppressionSettings s = Settings;
            building = mode == MoveMode.Build && FuelCodes.IsBurnable(fuelHere);
            bool dozer = r.Type == ResourceType.Dozer;
            if (dozer && slopePct > s.dozerMaxSlopePct) return 0.0;
            if (building)
            {
                // A dozer uses the "Down" row only when the elevation falls along the build direction (decision D39).
                return dozer
                    ? SuppressionTables.DozerBuildMps(fuelHere, slopePct, rise > -1.0e-3)
                    : SuppressionTables.HandCrewBuildMps(r.Type == ResourceType.HandCrewType1, fuelHere);
            }
            double travel = dozer ? s.DozerTravel(slopePct) : s.HandCrewTravel(slopePct);
            return mode == MoveMode.BurnOut ? travel * s.burnoutSpeedFactor : travel;
        }

        // Moves a Resource toward a point for at most timeLeft seconds. Returns true when the Resource is at the point.
        // blocked is true when the Resource cannot go on. With dry, the call changes only the Resource and the Order.
        bool Advance(Resource r, Order o, Vector2 target, MoveMode mode, ref double timeLeft, bool dry, out bool blocked)
        {
            blocked = false;
            while (true)
            {
                double dx = target.x - r.X, dz = target.y - r.Z;
                double distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance < 1.0e-6) return true;
                if (timeLeft <= 1.0e-9) return false;
                double step = Math.Min(distance, StepM);
                double nx = r.X + dx / distance * step, nz = r.Z + dz / distance * step;
                // A ground Resource does not enter water.
                if (FuelAt(nx, nz) == FuelCodes.Water)
                {
                    r.Note = "Blocked by water";
                    blocked = true;
                    return false;
                }
                double rise = Elevation(nx, nz) - Elevation(r.X, r.Z);
                double slopePct = Math.Abs(rise) / step * 100.0;
                double surface = Math.Sqrt(step * step + rise * rise);
                int fuelHere = FuelAt(r.X, r.Z);
                double rate = Rate(r, mode, fuelHere, slopePct, rise, out bool building);
                if (rate <= 0.0)
                {
                    r.State = ResourceState.TooSteep;
                    r.Note = "";
                    blocked = true;
                    return false;
                }
                double need = surface / rate;
                double share = need <= timeLeft ? 1.0 : timeLeft / need;
                timeLeft -= need * share;
                if (building && !dry) MarkCell(r, dx, dz);
                r.X += (nx - r.X) * share;
                r.Z += (nz - r.Z) * share;
                if (mode != MoveMode.Travel) o.DoneM += surface * share;
                if (building)
                {
                    r.LineM += surface * share;
                    if (!dry) MarkCell(r, dx, dz);
                }
                else r.HasLastCell = false;
                if (mode == MoveMode.BurnOut && !dry)
                {
                    _burnPoints.Add(new Vector2((float)r.X, (float)r.Z));
                    r.BurnoutUntilS = _tickEndS + Settings.burnoutGraceS;
                }
                r.State = mode == MoveMode.Travel ? ResourceState.Traveling : mode == MoveMode.Build ? ResourceState.Building : ResourceState.BurningOut;
                if (share < 1.0) return false;
            }
        }

        // Adds the cell of the Resource to the Fireline. Each cell of the line shares an edge with the next cell.
        void MarkCell(Resource r, double dx, double dz)
        {
            int i = (int)Math.Floor(r.X / GridSpec.FireCellSizeM), j = (int)Math.Floor(r.Z / GridSpec.FireCellSizeM);
            if (r.HasLastCell && r.LastCellI == i && r.LastCellJ == j) return;
            bool dozer = r.Type == ResourceType.Dozer;
            // A step to a cell that touches the last cell at a corner gets one more cell.
            if (r.HasLastCell && r.LastCellI != i && r.LastCellJ != j) AddCell(i, r.LastCellJ, dozer, dx, dz);
            AddCell(i, j, dozer, dx, dz);
            r.LastCellI = i;
            r.LastCellJ = j;
            r.HasLastCell = true;
        }

        void AddCell(int i, int j, bool dozer, double dx, double dz)
        {
            _pendingCells.Add(new Vector4(i, j, dozer ? 2 : 1, 0));
            // A dozer line is 2 cells wide: the second cell is at the side of the travel direction.
            if (!dozer) return;
            if (Math.Abs(dx) >= Math.Abs(dz)) _pendingCells.Add(new Vector4(i, j + 1, 2, 0));
            else _pendingCells.Add(new Vector4(i + 1, j, 2, 0));
        }

        // Runs the queue of a ground Resource for one Tick. With dry, the call is an estimate with no fire.
        void RunGround(Resource r, double seconds, bool dry)
        {
            double timeLeft = seconds;
            while (r.Queue.Count > 0 && timeLeft > 1.0e-9)
            {
                Order o = r.Queue[0];
                bool blocked;
                if (!o.ReachedStart)
                {
                    // The Resource travels in a straight line to the first point of the Order.
                    if (!Advance(r, o, o.Points[0], MoveMode.Travel, ref timeLeft, dry, out blocked))
                    {
                        if (blocked) { StopBlocked(r); return; }
                        break;
                    }
                    o.ReachedStart = true;
                    r.HasLastCell = false;
                }
                MoveMode mode = o.Kind == OrderKind.BuildFireline ? MoveMode.Build : o.Kind == OrderKind.BurnOut ? MoveMode.BurnOut : MoveMode.Travel;
                bool done = true;
                while (o.Next < o.Points.Count)
                {
                    if (!Advance(r, o, o.Points[o.Next], mode, ref timeLeft, dry, out blocked))
                    {
                        if (blocked) { StopBlocked(r); return; }
                        done = false;
                        break;
                    }
                    o.Next++;
                }
                if (!done) break;
                r.Queue.RemoveAt(0);
                r.HasLastCell = false;
            }
            if (r.Queue.Count == 0) r.State = ResourceState.Idle;
        }

        // Water ends the Order. A slope that is too steep keeps the Order until the user cancels it.
        void StopBlocked(Resource r)
        {
            r.HasLastCell = false;
            if (r.State == ResourceState.TooSteep) return;
            if (r.Queue.Count > 0) r.Queue.RemoveAt(0);
            r.State = ResourceState.Idle;
        }

        /// <summary>
        /// The times of an Order for a Resource: the time of the Orders in the queue, the travel time to the start,
        /// and the work time. The estimate uses the tables only and no value from the future of the simulation.
        /// </summary>
        /// <summary>The reason that a Resource cannot finish a line, for the help text of an Order tool (decision D47).</summary>
        public string ImpossibleReason(Resource r) => r != null && r.Type == ResourceType.Dozer
            ? $"A dozer cannot cross a slope steeper than {Settings.dozerMaxSlopePct:F0} percent, or water."
            : "A part of the way is on ground that the Resource cannot cross.";

        public OrderEstimate Estimate(Resource r, OrderKind kind, IReadOnlyList<Vector2> points)
        {
            var estimate = new OrderEstimate();
            if (r == null || !r.IsGround || !r.Placed || points == null || points.Count < 2 || _app == null || _app.Scenario == null) return estimate;
            Measure.Line(points, (x, z) => _app.SampleElevation(x, z), out estimate.LengthM, out estimate.SurfaceM, out _);
            const double far = 1.0e9;
            Resource copy = r.Clone();
            copy.Note = "";
            // The Orders of the queue.
            estimate.QueueS = copy.Queue.Count > 0 ? RunGroundMeasured(copy, far) : 0.0;
            bool possible = copy.Queue.Count == 0;
            // The travel to the first point, then the line.
            var order = new Order { Kind = kind, Points = new List<Vector2>(points) };
            double travel = far;
            possible &= Advance(copy, order, points[0], MoveMode.Travel, ref travel, true, out _);
            estimate.TravelS = far - travel;
            order.ReachedStart = true;
            copy.Queue.Add(order);
            estimate.WorkS = RunGroundMeasured(copy, far);
            estimate.Possible = possible && copy.Queue.Count == 0;
            estimate.CompleteS = _app.Clock.Seconds + estimate.QueueS + estimate.TravelS + estimate.WorkS;
            return estimate;
        }

        // Runs the queue of a copy of a Resource with no fire, and returns the time that the queue takes.
        double RunGroundMeasured(Resource copy, double budget)
        {
            double timeLeft = budget;
            while (copy.Queue.Count > 0)
            {
                Order o = copy.Queue[0];
                bool blocked;
                if (!o.ReachedStart)
                {
                    if (!Advance(copy, o, o.Points[0], MoveMode.Travel, ref timeLeft, true, out blocked)) break;
                    o.ReachedStart = true;
                }
                MoveMode mode = o.Kind == OrderKind.BuildFireline ? MoveMode.Build : o.Kind == OrderKind.BurnOut ? MoveMode.BurnOut : MoveMode.Travel;
                bool done = true;
                while (o.Next < o.Points.Count)
                {
                    if (!Advance(copy, o, o.Points[o.Next], mode, ref timeLeft, true, out blocked)) { done = false; break; }
                    o.Next++;
                }
                if (!done) break;
                copy.Queue.RemoveAt(0);
            }
            return budget - timeLeft;
        }

        // ---- the Resource update ----

        // The end of a Tick: the fire near each ground Resource, the movement, the Drops, and the decay of the water.
        void OnTickEnd(long tick)
        {
            UpdateResources(tick);
            // The firebrand update runs after the Resource update.
            if (Firebrands != null) Firebrands.OnTickEnd(tick);
        }

        /// <summary>The Firebrands of the scene, or null.</summary>
        public Firebrands Firebrands { get; private set; }

        void UpdateResources(long tick)
        {
            if (_off || suppressionCompute == null || _app == null || _app.Scenario == null) return;
            double dt = _app.Scheduler.TickSeconds;
            double now = (tick + 1) * dt;
            _tickEndS = now;
            ApplySettings();

            bool ground = false;
            foreach (Resource r in _resources)
                if (r.IsGround && r.Placed && r.State != ResourceState.Overrun) ground = true;
            if (ground) Sense();

            bool changed = false;
            foreach (Resource r in _resources)
            {
                ResourceState before = r.State;
                int queue = r.Queue.Count;
                if (r.IsAircraft) UpdateAircraft(r, now);
                else if (r.Placed && r.State != ResourceState.Overrun) UpdateGround(r, dt);
                if (r.State != before || r.Queue.Count != queue) changed = true;
            }

            FlushCells();
            if (_burnPoints.Count > 0)
            {
                // A Burnout ignites each burnable, unburned cell near the line as the crew passes.
                foreach (Vector2 p in _burnPoints) _app.Spread.Ignite(p, Settings.burnoutRadiusM, now, true);
                _burnPoints.Clear();
                _app.Spread.FinishIgnitions();
            }
            if (_waterTicksLeft > 0 && (tick + 1) % WaterDecayTicks == 0) DecayWater(dt * WaterDecayTicks);
            if (changed) Notify();
        }

        double _tickEndS;

        /// <summary>
        /// Builds a fuel break along a line at once, at the Sim Clock time of the call, with no Resource and no travel
        /// (docs/decisions.md, decision D53). A fuel break is a Fireline of the dozer type. The call works with
        /// Lesson Mode on or off. Returns the length of the line along the ground, m, or 0 when nothing was built.
        /// </summary>
        public double BuildFuelBreak(IReadOnlyList<Vector2> points)
        {
            if (points == null || points.Count < 2 || suppressionCompute == null || _app == null || _app.Scenario == null) return 0.0;
            var flat = new float[points.Count * 2];
            for (int k = 0; k < points.Count; k++) { flat[2 * k] = points[k].x; flat[2 * k + 1] = points[k].y; }
            _app.RecordAction(LessonAction.FuelBreak, -1, flat);
            BuildLineNow(points, true);
            FuelBreakCount++;
            Notify();
            return SurfaceLength(points);
        }

        /// <summary>The number of fuel breaks that the user built since the last load or reset of the Scenario.</summary>
        public int FuelBreakCount { get; private set; }

        /// <summary>
        /// Writes a Fireline along a line at once, with no Resource. The tests and the tools of a Scenario author
        /// use this. The cells are the cells that a Resource writes along the same line.
        /// </summary>
        public void BuildLineNow(IReadOnlyList<Vector2> points, bool dozer)
        {
            if (points == null || points.Count < 2 || suppressionCompute == null || _app == null || _app.Scenario == null) return;
            var walker = new Resource { Type = dozer ? ResourceType.Dozer : ResourceType.HandCrewType1 };
            for (int k = 0; k + 1 < points.Count; k++)
            {
                Vector2 a = points[k], b = points[k + 1];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b)));
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                    walker.X = p.x;
                    walker.Z = p.y;
                    MarkCell(walker, b.x - a.x, b.y - a.y);
                }
            }
            FlushCells();
            _app.Spread.RunBehavior(true);
        }

        void UpdateGround(Resource r, double dt)
        {
            Vector4 sense = _senseResult[r.Index];
            // A crew that burns out works next to the fire that it sets (decision D39).
            if (_tickEndS < r.BurnoutUntilS || (r.Queue.Count > 0 && r.Queue[0].Kind == OrderKind.BurnOut && r.Queue[0].ReachedStart))
                sense = Vector4.zero;
            // A Resource whose cell ignites is overrun and does no more work in the run.
            if (sense.y > 0.5f)
            {
                r.State = ResourceState.Overrun;
                r.Queue.Clear();
                r.HasLastCell = false;
                return;
            }
            // A ground Resource stops while a flaming cell is close, and goes on when the fire is out.
            if (sense.x > 0.5f)
            {
                r.State = ResourceState.StoppedFireClose;
                return;
            }
            if (r.State == ResourceState.TooSteep && r.Queue.Count > 0)
            {
                // The Resource tries again: the user can have cancelled the Order that was too steep.
                r.State = ResourceState.Idle;
            }
            if (r.Queue.Count == 0)
            {
                r.State = ResourceState.Idle;
                return;
            }
            r.Note = "";
            RunGround(r, dt, false);
        }

        void UpdateAircraft(Resource r, double now)
        {
            if (r.Queue.Count == 0) { r.State = ResourceState.Idle; return; }
            Order o = r.Queue[0];
            ScenarioData.ResourcesData data = _app.Scenario.Data.resources ?? new ScenarioData.ResourcesData();
            bool tanker = r.Type == ResourceType.AirTanker;
            if (double.IsNaN(o.LandS))
            {
                // The first Drop lands the "first drop" time after the Order. A later Drop lands no sooner than the
                // turnaround time after the Drop before.
                double first = (tanker ? data.airTankerFirstDropMin : data.helicopterFirstDropMin) * 60.0;
                double turnaround = (tanker ? data.airTankerTurnaroundMin : data.helicopterTurnaroundMin) * 60.0;
                o.LandS = double.IsNaN(r.LastDropS) ? o.IssuedS + first : Math.Max(o.IssuedS, r.LastDropS + turnaround);
            }
            r.State = ResourceState.Inbound;
            if (now < o.LandS - 1.0e-6) return;
            ApplyDrop(r, o);
            r.LastDropS = now;
            r.Drops++;
            r.Queue.RemoveAt(0);
            if (r.Queue.Count == 0) r.State = ResourceState.Idle;
        }

        /// <summary>The swath of a Drop: the length and the width, m.</summary>
        public Vector2 SwathSize(ResourceType type, int coverageLevel)
        {
            SuppressionSettings s = Settings;
            bool tanker = type == ResourceType.AirTanker;
            float width = tanker ? s.airTankerSwathWidthM : s.helicopterSwathWidthM;
            double length = SuppressionTables.SwathLengthM(tanker ? s.airTankerCapacityL : s.helicopterCapacityL, s.dropEfficiency, Mathf.Max(coverageLevel, 1), width);
            return new Vector2((float)length, width);
        }

        // Writes the coverage ratio of a Drop to every cell of the swath, in one Tick.
        void ApplyDrop(Resource r, Order o)
        {
            Vector2 start = o.Points[0];
            Vector2 direction = (o.Points[1] - o.Points[0]).normalized;
            if (direction.sqrMagnitude < 0.5f) direction = Vector2.right;
            Vector2 size = SwathSize(r.Type, o.CoverageLevel);
            bool water = r.Type == ResourceType.Helicopter;
            float cell = GridSpec.FireCellSizeM;
            Vector2 end = start + direction * size.x;
            float margin = size.y * 0.5f + cell;
            int x0 = Mathf.FloorToInt((Mathf.Min(start.x, end.x) - margin) / cell), z0 = Mathf.FloorToInt((Mathf.Min(start.y, end.y) - margin) / cell);
            int x1 = Mathf.CeilToInt((Mathf.Max(start.x, end.x) + margin) / cell), z1 = Mathf.CeilToInt((Mathf.Max(start.y, end.y) + margin) / cell);

            var required = new Vector4[16];
            for (int code = 0; code < 16; code++) required[code] = new Vector4(SuppressionTables.RequiredCoverage(code), 0f, 0f, 0f);
            SetGrid();
            suppressionCompute.SetVector("_DropLine", new Vector4(start.x, start.y, direction.x, direction.y));
            suppressionCompute.SetVector("_DropSize", new Vector4(size.x, size.y, o.CoverageLevel, water ? 1f : 0f));
            suppressionCompute.SetInts("_DropOrigin", x0, z0);
            suppressionCompute.SetVectorArray("_RequiredCoverage", required);
            suppressionCompute.SetTexture(_drop, "_Fuel", _app.Registry.Get(SimTextures.Fuel));
            suppressionCompute.SetTexture(_drop, "_TreatmentOut", _app.Registry.Get(SimTextures.Treatment));
            suppressionCompute.Dispatch(_drop, (x1 - x0 + 8) / 8, (z1 - z0 + 8) / 8, 1);
            _app.Spread.TreatmentOn = true;
            if (water)
            {
                _waterDrops++;
                // The water is gone after 255 decay steps at most.
                _waterTicksLeft = 256L * WaterDecayTicks;
            }
            else _retardantDrops++;
            _dropEffects.Add(new DropEffect { Start = start, Direction = direction, LengthM = size.x, WidthM = size.y, Water = water, RealTime = Time.realtimeSinceStartup });
            _app.Spread.RunBehavior(true);
        }

        void SetGrid()
        {
            suppressionCompute.SetInt("_FireGridSize", _app.Scenario.Grid.FireCells);
            suppressionCompute.SetFloat("_FireCellSize", GridSpec.FireCellSizeM);
            suppressionCompute.SetFloat("_Now", (float)_app.Spread.FireTime);
        }

        // Writes the finished Fireline cells of the Tick to the Treatment.
        void FlushCells()
        {
            if (_pendingCells.Count == 0) return;
            var data = new int[CellBufferSize * 4];
            for (int offset = 0; offset < _pendingCells.Count; offset += CellBufferSize)
            {
                int count = Mathf.Min(CellBufferSize, _pendingCells.Count - offset);
                for (int k = 0; k < count; k++)
                {
                    Vector4 c = _pendingCells[offset + k];
                    data[4 * k] = (int)c.x; data[4 * k + 1] = (int)c.y; data[4 * k + 2] = (int)c.z; data[4 * k + 3] = 0;
                }
                _cellBuffer.SetData(data);
                SetGrid();
                suppressionCompute.SetInt("_CellCount", count);
                suppressionCompute.SetBuffer(_writeCells, "_Cells", _cellBuffer);
                suppressionCompute.SetTexture(_writeCells, "_TreatmentOut", _app.Registry.Get(SimTextures.Treatment));
                suppressionCompute.Dispatch(_writeCells, (count + 63) / 64, 1, 1);
            }
            _pendingCells.Clear();
            _app.Spread.TreatmentOn = true;
        }

        // One decay step of the water: 60 seconds of the Sim Clock.
        void DecayWater(double seconds)
        {
            SetGrid();
            suppressionCompute.SetFloat("_WaterFactor", (float)Math.Exp(-seconds / Mathf.Max(Settings.waterLifeS, 1f)));
            suppressionCompute.SetTexture(_waterDecay, "_TreatmentOut", _app.Registry.Get(SimTextures.Treatment));
            int groups = (_app.Scenario.Grid.FireCells + 7) / 8;
            suppressionCompute.Dispatch(_waterDecay, groups, groups, 1);
            _waterTicksLeft = Math.Max(0, _waterTicksLeft - WaterDecayTicks);
        }

        // Reads the fire near each ground Resource. The readback waits, so the result belongs to the Tick.
        void Sense()
        {
            int count = Mathf.Min(_resources.Count, MaxResources);
            for (int k = 0; k < MaxResources; k++)
            {
                Resource r = k < count ? _resources[k] : null;
                // A Resource that is not on the ground has a position far outside the Fire Grid.
                _sensePoints[k] = r != null && r.IsGround && r.Placed ? new Vector4((float)r.X, (float)r.Z, 0f, 0f) : new Vector4(-1.0e6f, -1.0e6f, 0f, 0f);
            }
            SetGrid();
            suppressionCompute.SetInt("_SenseCount", count);
            suppressionCompute.SetFloat("_SenseRadiusM", Settings.fireCloseM);
            suppressionCompute.SetVectorArray("_SensePoints", _sensePoints);
            suppressionCompute.SetTexture(_sense, "_ArrivalRead", _app.Registry.Get(SimTextures.ArrivalTime));
            suppressionCompute.SetTexture(_sense, "_TreatmentRead", _app.Registry.Get(SimTextures.Treatment));
            suppressionCompute.SetTexture(_sense, "_SpreadBRead", _app.Registry.Get(SimTextures.SpreadB));
            suppressionCompute.SetBuffer(_sense, "_SenseOut", _senseBuffer);
            suppressionCompute.Dispatch(_sense, 1, 1, 1);
            _senseBuffer.GetData(_senseResult);
        }

        /// <summary>Counts the Treatment cells: hand line, dozer line, breached Fireline, retardant, and water.</summary>
        public uint[] CountTreatment()
        {
            var counts = new uint[8];
            if (suppressionCompute == null || _app == null || _app.Scenario == null) return counts;
            _countBuffer.SetData(counts);
            SetGrid();
            suppressionCompute.SetTexture(_count, "_TreatmentRead", _app.Registry.Get(SimTextures.Treatment));
            suppressionCompute.SetBuffer(_count, "_Counts", _countBuffer);
            int groups = (_app.Scenario.Grid.FireCells + 7) / 8;
            suppressionCompute.Dispatch(_count, groups, groups, 1);
            _countBuffer.GetData(counts);
            return counts;
        }

        // ---- the plan Score Card ----

        /// <summary>The values of the plan Score Card at the Sim Clock value.</summary>
        public PlanScore ComputeScore()
        {
            var score = new PlanScore();
            if (_app == null || _app.Spread == null) return score;
            _app.Spread.RefreshStatsNow();
            score.BurnedHa = _app.Spread.BurnedAreaHa;
            score.EndClockS = _app.Clock.Seconds;
            GhostRun baseline = _snapshots != null ? _snapshots.Baseline : null;
            if (baseline != null)
            {
                score.HasBaseline = true;
                score.BaselineHa = baseline.BurnedHa;
                score.SavedHa = score.BaselineHa - score.BurnedHa;
                score.SavedPct = score.BaselineHa > 0.0 ? 100.0 * score.SavedHa / score.BaselineHa : 0.0;
            }
            foreach (Resource r in _resources)
            {
                if (r.Type == ResourceType.Dozer) score.DozerLineM += r.LineM;
                else if (r.IsHandCrew) score.HandLineM += r.LineM;
                if (r.State == ResourceState.Overrun) score.Overrun++;
            }
            // A hand line has one cell per 2 m of line, and a dozer line has two.
            uint[] counts = CountTreatment();
            score.BreachedM = (counts[2] - counts[5]) * (double)GridSpec.FireCellSizeM + counts[5] * 0.5 * GridSpec.FireCellSizeM;
            score.RetardantDrops = _retardantDrops;
            score.WaterDrops = _waterDrops;
            score.SpotFires = Firebrands != null ? (int)Firebrands.ReadStats().SpotFires : SpotFires;
            return score;
        }

        // A Ghost Run holds the Score Card values of its run.
        void OnGhostKept(GhostRun ghost)
        {
            PlanScore score = ComputeScore();
            ghost.BurnedHa = score.BurnedHa;
            ghost.ScoreValues["Burned area (ha)"] = score.BurnedHa;
            ghost.ScoreValues["Hand line (m)"] = score.HandLineM;
            ghost.ScoreValues["Dozer line (m)"] = score.DozerLineM;
            ghost.ScoreValues["Fireline breached (m)"] = score.BreachedM;
            ghost.ScoreValues["Retardant Drops"] = score.RetardantDrops;
            ghost.ScoreValues["Water Drops"] = score.WaterDrops;
            ghost.ScoreValues["Spot Fires"] = score.SpotFires;
            ghost.ScoreValues["Resources overrun"] = score.Overrun;
        }

        // ---- Snapshots ----

        sealed class SavedState
        {
            public List<Resource> Resources = new List<Resource>();
            public int NextOrderId, RetardantDrops, WaterDrops, SpotFires;
            public long WaterTicksLeft;
        }

        void OnCapture(Snapshot s)
        {
            var state = new SavedState { NextOrderId = _nextOrderId, RetardantDrops = _retardantDrops, WaterDrops = _waterDrops, SpotFires = SpotFires, WaterTicksLeft = _waterTicksLeft };
            foreach (Resource r in _resources) state.Resources.Add(r.Clone());
            s.Extra["suppression"] = state;
        }

        void OnRestore(Snapshot s)
        {
            _off = false;
            if (!s.Extra.TryGetValue("suppression", out object saved) || !(saved is SavedState state)) return;
            _resources.Clear();
            foreach (Resource r in state.Resources) _resources.Add(r.Clone());
            _nextOrderId = state.NextOrderId;
            _retardantDrops = state.RetardantDrops;
            _waterDrops = state.WaterDrops;
            SpotFires = state.SpotFires;
            _waterTicksLeft = state.WaterTicksLeft;
            _pendingCells.Clear();
            _burnPoints.Clear();
            Ui?.OnRestored();
            Notify();
        }

        // The Baseline Run is a run with no suppression actions: every Resource is off.
        void OnBaselineStarting()
        {
            _off = true;
            foreach (Resource r in _resources) r.Queue.Clear();
        }

        void Update()
        {
            // A Drop stays on show for 10 seconds of real time.
            if (_dropEffects.Count > 0) _dropEffects.RemoveAll(d => Time.realtimeSinceStartup - d.RealTime > 10f);
            Ui?.Update();
        }

        void LateUpdate() => Ui?.LateUpdate();

        internal FireCAApp App => _app;
        internal Snapshots SnapshotsRef => _snapshots;
    }
}
