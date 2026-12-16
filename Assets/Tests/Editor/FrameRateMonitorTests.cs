using GravityPuzzle.Infrastructure.Services;
using NUnit.Framework;

namespace GravityPuzzle.Tests.Editor
{
    public sealed class FrameRateMonitorTests
    {
        [Test]
        public void SteadyFrames_ReportTheirRate()
        {
            var monitor = new FrameRateMonitor(4);
            for (int frame = 0; frame < 4; frame++)
                monitor.AddFrame(1f / 60f);

            Assert.That(monitor.AverageFramesPerSecond, Is.EqualTo(60f).Within(.01f));
            Assert.That(monitor.WorstFrameMilliseconds, Is.EqualTo(1000f / 60f).Within(.01f));
        }

        [Test]
        public void Window_ForgetsFramesOlderThanItsLength()
        {
            var monitor = new FrameRateMonitor(2);
            monitor.AddFrame(.1f);
            monitor.AddFrame(.02f);
            monitor.AddFrame(.02f);

            Assert.That(monitor.SampleCount, Is.EqualTo(2));
            Assert.That(monitor.AverageFramesPerSecond, Is.EqualTo(50f).Within(.01f));
            Assert.That(monitor.WorstFrameMilliseconds, Is.EqualTo(20f).Within(.01f));
        }

        [Test]
        public void NoFrames_ReportsZero()
        {
            var monitor = new FrameRateMonitor(8);
            monitor.AddFrame(0f);

            Assert.That(monitor.AverageFramesPerSecond, Is.Zero);
            Assert.That(monitor.WorstFrameMilliseconds, Is.Zero);
        }
    }
}
