using NUnit.Framework;

using Vintagestory.API.Common;

namespace RequirementLib.Tests
{
    public sealed class VersionAndIntegrationTests
    {
        [TestCase("2.3.9", IntegrationState.VersionTooLow)]
        [TestCase("2.4.0-rc.1", IntegrationState.VersionTooLow)]
        [TestCase("2.4.0", IntegrationState.Available)]
        [TestCase("2.4.0+pack", IntegrationState.Available)]
        [TestCase("2.5.0", IntegrationState.VersionTooHigh)]
        [TestCase(null, IntegrationState.InvalidModVersion)]
        [TestCase("not-a-version", IntegrationState.InvalidModVersion)]
        public void MatchesInclusiveMinimumAndExclusiveMaximum(string? installed, IntegrationState expected)
        {
            ModVersionRange range = new("2.4.0", "2.5.0");

            Assert.That(range.Match(installed), Is.EqualTo(expected));
        }

        [TestCase("2.5.0", "2.5.0")]
        [TestCase("3.0.0", "2.5.0")]
        [TestCase("invalid", null)]
        public void RejectsInvalidRanges(string minimum, string? maximum)
        {
            Assert.That(() => new ModVersionRange(minimum, maximum), Throws.ArgumentException);
        }

        private static readonly string[] expected = ["first"];

        [Test]
        public void ResolvingServiceTwiceRunsPendingCallbackOnce()
        {
            IntegrationRegistration registration = MakeRegistration();
            List<object> services = [];
            RecordingLogger logger = new();
            registration.WaitForService("test-service", services.Add);

            registration.ResolveService("first", logger);
            registration.ResolveService("second", logger);

            Assert.Multiple(() =>
            {
                Assert.That(services, Is.EqualTo(expected));
                Assert.That(registration.Status.State, Is.EqualTo(IntegrationState.Initialized));
            });
        }

        [Test]
        public void CancellingPendingServicePreventsItsCallback()
        {
            IntegrationRegistration registration = MakeRegistration();
            registration.WaitForService("test-service", _ => Assert.Fail("Cancelled callback ran."));

            registration.Dispose();
            registration.ResolveService("ready", new RecordingLogger());

            Assert.That(registration.Status.State, Is.EqualTo(IntegrationState.Cancelled));
        }

        [Test]
        public void CallbackFailureIsReportedWithoutEscaping()
        {
            IntegrationRegistration registration = MakeRegistration();
            RecordingLogger logger = new();

            registration.Run(() => throw new InvalidOperationException("fixture failure"), logger);

            Assert.Multiple(() =>
            {
                Assert.That(registration.Status.State, Is.EqualTo(IntegrationState.Failed));
                Assert.That(registration.Status.Message, Is.EqualTo("fixture failure"));
                Assert.That(logger.Messages, Has.Some.Contains("fixture failure"));
            });
        }

        private static IntegrationRegistration MakeRegistration() =>
            new("owner", new IntegrationStatus(IntegrationState.Available, "provider", "1.0.0", null, "Available"));

        private sealed class RecordingLogger : LoggerBase
        {
            internal List<string> Messages { get; } = [];

            protected override void LogImpl(EnumLogType logType, string message, params object[] args)
            {
                Messages.Add(message);
            }
        }
    }
}
