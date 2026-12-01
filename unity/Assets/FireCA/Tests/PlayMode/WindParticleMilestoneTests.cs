using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FireCA.Tests
{
    /// <summary>
    /// PlayMode tests of milestone M15: the acceptance criteria of the Wind Particles with trails
    /// (docs/09-milestone-m15.md and docs/decisions.md, decision D45).
    /// </summary>
    public sealed class WindParticleMilestoneTests
    {
        FireCAApp _app;
        WindParticles _particles;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync("FireCA", LoadSceneMode.Single);
            yield return null;
            yield return null;
            _app = FireCAApp.Instance;
            Assert.IsNotNull(_app);
            _particles = Object.FindFirstObjectByType<WindParticles>();
            Assert.IsNotNull(_particles);
            float start = Time.realtimeSinceStartup;
            while ((_app.Scenario == null || _app.Scheduler == null || _app.Scheduler.SpinningUp) && Time.realtimeSinceStartup - start < 60f) yield return null;
            Assert.IsNotNull(_app.Scenario, "No Scenario is loaded.");
            Assert.IsFalse(_app.Scheduler.SpinningUp, "The spin-up did not end.");
        }

        static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        [Test]
        public void Criterion1_TheDefaultCountIsSmall_AndTheBuffersAreSmall()
        {
            Assert.LessOrEqual(WindParticles.DefaultCount, 20000);
            Assert.AreEqual(WindParticles.DefaultCount, _particles.Count);
            Assert.Less(_particles.BufferBytes, 8L * 1024 * 1024);
            Debug.Log($"[FireCA test] Wind Particles: {_particles.Count} particles, {_particles.BufferBytes / 1024f / 1024f:F2} MB.");
        }

        [UnityTest]
        public IEnumerator Criteria2And3_ATrailFollowsItsParticle_AndNoTrailCrossesTheMap()
        {
            yield return Wait(5f);
            float[] particles = _particles.ReadParticles();
            float[] trails = _particles.ReadTrails();
            Assert.IsNotNull(particles);
            Assert.IsNotNull(trails);
            int n = WindParticles.TrailPoints;
            int old = 0, withTrail = 0;
            float longest = 0f;
            double lengthSum = 0.0;
            for (int i = 0; i < _particles.Count; i++)
            {
                var head = new Vector3(particles[i * 8], particles[i * 8 + 1], particles[i * 8 + 2]);
                float age = particles[i * 8 + 3];
                Vector3 previous = head;
                float length = 0f;
                Vector3 newest = Vector3.zero, oldest = Vector3.zero;
                for (int k = 0; k < n; k++)
                {
                    int o = (i * n + k) * 4;
                    var point = new Vector3(trails[o], trails[o + 1], trails[o + 2]);
                    float segment = Vector3.Distance(previous, point);
                    longest = Mathf.Max(longest, segment);
                    length += segment;
                    previous = point;
                    if (k == 0) newest = point;
                    if (k == n - 1) oldest = point;
                }
                // A particle that is older than the time of a whole trail has a whole trail.
                if (age < n * WindParticles.TrailIntervalS + 0.5f || age > _particles.LifeS - 0.5f) continue;
                old++;
                lengthSum += length;
                if (length > 5f && Vector3.Distance(head, newest) < Vector3.Distance(head, oldest)) withTrail++;
            }
            Assert.Greater(old, _particles.Count / 4, "Too few particles are old enough for the test.");
            float share = withTrail / (float)old;
            Debug.Log($"[FireCA test] Wind Particles: {old} particles with a whole trail, share with a trail behind the head {share:P1}, " +
                $"mean trail length {lengthSum / old:F0} m, longest segment {longest:F0} m.");
            Assert.GreaterOrEqual(share, 0.8f, "Criterion 2: a trail must lie behind its particle.");
            // Criterion 3: 60 m/s of wind gives a segment of 360 m at the particle speed scale. A trail that
            // crossed the map after a new spawn would hold a segment of some kilometers.
            Assert.Less(longest, 400f, "Criterion 3: a trail has a segment that is too long.");
        }

        [UnityTest]
        public IEnumerator Criterion4_WithAWindNest_MoreParticlesAreOverTheBox()
        {
            _app.WindNestEnabled = true;
            var ignition = _app.Scenario.Data.ignitions[0];
            Assert.IsTrue(_app.PlaceWindNest(new Vector2(ignition.xM, ignition.zM)) || _app.Nest.Active, "The Wind Nest was not placed.");
            WindDomain d = _app.Nest.Domain;
            _particles.Respawn();
            yield return Wait(1f);
            float[] particles = _particles.ReadParticles();
            int inside = 0;
            for (int i = 0; i < _particles.Count; i++)
            {
                float x = particles[i * 8], z = particles[i * 8 + 2];
                if (x >= d.OriginXZ.x && x <= d.OriginXZ.x + d.Extent.x && z >= d.OriginXZ.y && z <= d.OriginXZ.y + d.Extent.z) inside++;
            }
            float share = inside / (float)_particles.Count;
            float areaShare = d.Extent.x * d.Extent.z / (_app.Scenario.Grid.ExtentM * _app.Scenario.Grid.ExtentM);
            Debug.Log($"[FireCA test] Wind Particles: {share:P1} of the particles are over the box of the Wind Nest. The box is {areaShare:P1} of the area.");
            Assert.Greater(share, areaShare + 0.12f);
        }

        [UnityTest]
        public IEnumerator Criterion5_TheRibbonsAreDimmerAtNight()
        {
            _app.Clock.Playing = false;
            yield return Wait(0.5f);
            float day = _particles.Brightness;
            // 10 hours after the start at 12:00 solar time.
            _app.Clock.SetSeconds(10.0 * 3600.0);
            yield return Wait(0.5f);
            float night = _particles.Brightness;
            Debug.Log($"[FireCA test] Wind Particles: brightness {day:F2} by day and {night:F2} at night.");
            Assert.AreEqual(_particles.DayBrightness, day, 0.01f);
            Assert.AreEqual(_particles.NightBrightness, night, 0.01f);
            Assert.Less(night, day);
        }
    }
}
