using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FireCA
{
    /// <summary>One user action of a run in Lesson Mode, with the Tick at which the action took effect.</summary>
    [Serializable]
    public sealed class LessonAction
    {
        public const string Ignite = "ignite";                       // a: X (m), b: Z (m), c: radius (m)
        public const string ClearFire = "clearFire";
        public const string ManualWeather = "manualWeather";         // a: wind speed (m/s), b: wind from (deg), c: tempMaxC, d: tempMinC, e: rhMinPct
        public const string ScenarioWeather = "scenarioWeather";
        public const string LiveMoisture = "liveMoisture";           // a: fraction
        public const string CouplingGain = "couplingGain";           // a: value
        public const string WindNest = "windNest";                   // a: X (m), b: Z (m), c: cell size (m)
        public const string WindNestEnabled = "windNestEnabled";     // a: 1 or 0

        // The Orders of docs/07-suppression-spotting.md. r is the index of the Resource, and p holds X and Z of each point.
        public const string OrderPlace = "orderPlace";
        public const string OrderMove = "orderMove";
        public const string OrderFireline = "orderFireline";
        public const string OrderBurnOut = "orderBurnOut";
        public const string OrderDrop = "orderDrop";                 // p: start and a point in the direction. a: coverage level
        public const string OrderCancel = "orderCancel";             // a: the id of the Order
        public const string ClearTreatment = "clearTreatment";
        public const string FuelBreak = "fuelBreak";                 // p: X and Z of each point of the line
        public const string Firebrands = "firebrands";               // a: 1 or 0
        public const string FirebrandRate = "firebrandRate";         // a: the multiplier on brandRate, 0 to 4

        public long tick;
        public string kind;
        public float a, b, c, d, e;
        public int r;
        public float[] p;
    }

    /// <summary>The Action Log as a JSON file: the settings at Tick 0 and the list of actions.</summary>
    [Serializable]
    public sealed class ActionLogFile
    {
        public string scenario;
        public int seed = 1;
        public int lessonFireSteps = StepScheduler.DefaultLessonFireSteps;
        public float couplingGain = 1f;
        public bool windNestEnabled = true;
        public float windNestCellSizeM = WindNest.DefaultCellSizeM;
        public float advectionSharpness = WindSolver.DefaultAdvectionSharpness;
        public float vorticityConfinement = WindSolver.DefaultVorticityConfinement;
        public bool firebrands = true;
        public float firebrandRate = 1f;
        /// <summary>The start day of the run when it is not the day of the Scenario, or 0 (decision D50).</summary>
        public int startDay;
        /// <summary>The start solar hour of the run when it is not the hour of the Scenario, or -1.</summary>
        public float startHour = -1f;
        public List<LessonAction> actions = new List<LessonAction>();
    }

    /// <summary>
    /// The Action Log: the list of user actions of a run, each with the Tick at which the action took effect
    /// (docs/06-instruction-tools.md, "Fixed schedule"). A replay of the Action Log from Tick 0 gives the same run.
    /// </summary>
    public sealed class ActionLog
    {
        readonly List<LessonAction> _actions = new List<LessonAction>();

        public IReadOnlyList<LessonAction> Actions => _actions;
        public int Count => _actions.Count;

        public void Clear() => _actions.Clear();
        public void Add(LessonAction action) => _actions.Add(action);

        /// <summary>Removes the actions after the first count actions. A restore of a Snapshot calls this.</summary>
        public void Truncate(int count)
        {
            if (count < _actions.Count) _actions.RemoveRange(count, _actions.Count - count);
        }

        public static string Folder => Path.Combine(Application.persistentDataPath, "ActionLogs");

        public static void Save(ActionLogFile file, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(file, true));
        }

        public static ActionLogFile Load(string path) => JsonUtility.FromJson<ActionLogFile>(File.ReadAllText(path));
    }

    /// <summary>
    /// The seeded random function of the simulation (docs/06-instruction-tools.md, "Fixed schedule"). Every random
    /// value comes from a hash of the seed, the Tick number, an index of a cell or of a particle, and a stream
    /// number. FireCARandom.hlsl has the same function with the same results.
    /// </summary>
    public static class LessonRandom
    {
        /// <summary>The 32-bit hash "lowbias32".</summary>
        public static uint Hash(uint x)
        {
            unchecked
            {
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                x ^= x >> 16;
                return x;
            }
        }

        public static uint HashOf(uint seed, uint tick, uint index, uint stream)
        {
            unchecked
            {
                uint h = Hash(seed ^ 0x9e3779b9u);
                h = Hash(h ^ tick);
                h = Hash(h ^ index);
                return Hash(h ^ (stream * 0x85ebca6bu + 1u));
            }
        }

        /// <summary>A value from 0 (included) to 1 (not included), with 24 bits.</summary>
        public static float Value(uint seed, uint tick, uint index, uint stream = 0u) =>
            (HashOf(seed, tick, index, stream) >> 8) * (1f / 16777216f);
    }
}
