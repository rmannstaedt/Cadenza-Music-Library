using FluentAssertions;

namespace MusicLibrary.Tests;

public sealed class ApplicationReferenceTests
{
    [Fact]
    public void MusicLibraryExecutableReference_is_available_to_tests()
    {
        typeof(App).Assembly.GetName().Name.Should().Be("MusicLibrary");
    }
}
