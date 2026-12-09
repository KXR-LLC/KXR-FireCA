using NUnit.Framework;

namespace FireCA.Tests
{
    /// <summary>EditMode test of decision D53 (docs/decisions.md): Lesson Mode is off at startup.</summary>
    public sealed class StartupDefaultsTests
    {
        [Test]
        public void LessonModeIsOffAtStartup()
        {
            Assert.IsFalse(FireCAApp.StartupLessonMode);
        }
    }
}
