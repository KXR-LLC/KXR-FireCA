using NUnit.Framework;
using FireCA;

/// <summary>
/// The defaults of every PlayMode test. The tests of M1 to M11 keep their settings: Lesson Mode is off
/// (docs/08-milestones-m10-m14.md, "Rules for M10 to M14"). A test of Lesson Mode turns it on for itself.
/// The class has no namespace, so it applies to the whole test assembly.
/// </summary>
[SetUpFixture]
public sealed class TestDefaults
{
    [OneTimeSetUp]
    public void LessonModeOff()
    {
        FireCAApp.StartupLessonMode = false;
        // The tests of M1 to M13 run with the Firebrands switch off. A test of the Firebrands turns it on for itself.
        FireCAApp.StartupFirebrands = false;
    }

    [OneTimeTearDown]
    public void LessonModeDefault()
    {
        FireCAApp.StartupLessonMode = true;
        FireCAApp.StartupFirebrands = true;
    }
}
