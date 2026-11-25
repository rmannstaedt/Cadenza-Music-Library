using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Guards project dependencies and selected ownership boundaries using compiled type and assembly references.
public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void Domain_has_no_project_layer_dependencies()
    {
        ProjectReferences(typeof(Disc).Assembly)
            .Should().BeEmpty();
    }

    [Fact]
    public void Application_depends_only_on_domain_within_the_solution()
    {
        ProjectReferences(typeof(CadenzaEditingService).Assembly)
            .Should().Equal("Cadenza.Domain");
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_presentation()
    {
        ProjectReferences(typeof(DiscRepository).Assembly)
            .Should().NotContain("Cadenza.Presentation");
    }

    [Fact]
    public void Presentation_does_not_depend_on_infrastructure()
    {
        ProjectReferences(typeof(MainWindowViewModel).Assembly)
            .Should().NotContain("Cadenza.Infrastructure");
    }

    [Fact]
    public void Durable_persistence_components_do_not_accept_snapshot_publication_dependencies()
    {
        ConstructorParameterTypes(typeof(DiscRepository))
            .Should().NotContain(typeof(IAudioLocationSnapshot));
        ConstructorParameterTypes(typeof(CadenzaBackupService))
            .Should().NotContain(typeof(IAudioLocationSnapshot));
    }

    [Fact]
    public void Both_grid_managers_share_only_the_mechanical_generic_base()
    {
        typeof(LibraryRowsGridViewManager).BaseType.Should()
            .Be(typeof(DataGridRowsViewManagerBase<Cadenza.Application.Models.LibraryViewRow>));
        typeof(FolderTreeRowsGridViewManager).BaseType.Should()
            .Be(typeof(DataGridRowsViewManagerBase<FolderTreeRowViewModel>));
    }

    private static string[] ProjectReferences(System.Reflection.Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .Where(name => name?.StartsWith("Cadenza", StringComparison.Ordinal) == true)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray()!;

    private static Type[] ConstructorParameterTypes(Type type) =>
        type.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .ToArray();
}
