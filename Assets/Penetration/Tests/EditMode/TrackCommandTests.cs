using NUnit.Framework;
using Penetration.Vehicle;

namespace Penetration.Tests
{
    public sealed class TrackCommandTests
    {
        [TestCase(1f, 0f, 1f, 1f)]
        [TestCase(-1f, 0f, -1f, -1f)]
        [TestCase(0f, 1f, 1f, -1f)]
        [TestCase(0f, -1f, -1f, 1f)]
        [TestCase(1f, 0.5f, 1f, 1f / 3f)]
        public void DifferentialCommandsPreserveRatio(float throttle, float steer, float left, float right)
        {
            var command = TrackCommand.Mix(throttle, steer);
            Assert.That(command.Left, Is.EqualTo(left).Within(0.0001f));
            Assert.That(command.Right, Is.EqualTo(right).Within(0.0001f));
            Assert.That(command.Braking, Is.False);
        }

        [Test]
        public void IndependentCommandsAreBoundedAndCanBrake()
        {
            var command = new TrackCommand(2f, -3f, true);
            Assert.That(command.Left, Is.EqualTo(1f));
            Assert.That(command.Right, Is.EqualTo(-1f));
            Assert.That(command.Braking, Is.True);
        }

        [TestCase(0f, 0f, 0f, 0f)]
        [TestCase(1f, 0f, 1f, 1f)]
        [TestCase(-1f, 0f, -1f, -1f)]
        [TestCase(0f, -1f, -1f, 1f)]
        [TestCase(0f, 1f, 1f, -1f)]
        [TestCase(1f, -1f, 1f / 3f, 1f)]
        [TestCase(1f, 1f, 1f, 1f / 3f)]
        [TestCase(-1f, -1f, -1f / 3f, -1f)]
        [TestCase(-1f, 1f, -1f, -1f / 3f)]
        public void PlayerTurningFollowsTravelDirection(float throttle, float turn, float left, float right)
        {
            var command = TrackCommand.FromPlayerInput(throttle, turn);
            Assert.That(command.Left, Is.EqualTo(left).Within(0.0001f));
            Assert.That(command.Right, Is.EqualTo(right).Within(0.0001f));
        }
    }
}
