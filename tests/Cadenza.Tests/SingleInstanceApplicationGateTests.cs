using FluentAssertions;

namespace Cadenza.Tests;

// Checks the Windows session mutex rules that admit one interactive Cadenza process.
public sealed class SingleInstanceApplicationGateTests
{
    [Fact]
    public void Only_the_first_gate_owns_a_named_application_instance()
    {
        var mutexName = $@"Local\Cadenza.Tests.{Guid.NewGuid():N}";

        using var first = new SingleInstanceApplicationGate(mutexName);
        using var second = new SingleInstanceApplicationGate(mutexName);

        first.IsPrimaryInstance.Should().BeTrue();
        second.IsPrimaryInstance.Should().BeFalse();
    }

    [Fact]
    public void A_released_application_instance_can_be_acquired_again()
    {
        var mutexName = $@"Local\Cadenza.Tests.{Guid.NewGuid():N}";

        using (var first = new SingleInstanceApplicationGate(mutexName))
        {
            first.IsPrimaryInstance.Should().BeTrue();
        }

        using var replacement = new SingleInstanceApplicationGate(mutexName);

        replacement.IsPrimaryInstance.Should().BeTrue();
    }
}
