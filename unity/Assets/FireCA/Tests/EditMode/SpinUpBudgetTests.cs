using NUnit.Framework;

namespace FireCA.Tests
{
    /// <summary>The time budget of the spin-up (docs/decisions.md, decision D46).</summary>
    public sealed class SpinUpBudgetTests
    {
        [Test]
        public void FirstFrameRunsOneStep()
        {
            Assert.AreEqual(1, StepScheduler.SpinUpStepsFor(0f, 6));
        }

        [Test]
        public void FastGpuRunsTheFullCount()
        {
            // 21 ms is the Wind step of the RTX 5070 Ti Laptop GPU on its power adapter.
            Assert.AreEqual(6, StepScheduler.SpinUpStepsFor(3f, 6));
            Assert.AreEqual(6, StepScheduler.SpinUpStepsFor(21f, 6));
        }

        [Test]
        public void SlowGpuRunsFewerSteps()
        {
            Assert.AreEqual(2, StepScheduler.SpinUpStepsFor(100f, 6));
            // 500 ms is the Wind step of the same GPU on a power supply of 100 W.
            Assert.AreEqual(1, StepScheduler.SpinUpStepsFor(500f, 6));
            Assert.AreEqual(1, StepScheduler.SpinUpStepsFor(5000f, 60));
        }

        [Test]
        public void GpuWorkOfOneFrameStaysInTheBudget()
        {
            for (float stepMs = 1f; stepMs < 250f; stepMs += 7f)
            {
                int steps = StepScheduler.SpinUpStepsFor(stepMs, 60);
                Assert.LessOrEqual(steps * stepMs, StepScheduler.SpinUpBudgetMs + 1.0e-3f, $"step {stepMs} ms");
            }
        }
    }
}
