namespace Base.Tests;

/// <summary>The family's 3D pictures served once from the base (decision 843): only names of src/Base.Web/AppIcons are known.</summary>
public sealed class FamilyIconsTests
{
    [Fact]
    public void The_family_pictures_are_the_icon_svg_of_every_set_and_only_those()
    {
        var names = Base.Web.AppIcons.FamilyNames;
        var folders = Directory.GetDirectories(Repo.Path_("src", "Base.Web", "AppIcons")).Select(Path.GetFileName).Where(n => File.Exists(Repo.Path_("src", "Base.Web", "AppIcons", n!, "icon.svg")));
        Assert.Equal(folders.Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("..", names);
        Assert.Equal("/base/app-icons/to-do.svg", Base.Web.AppIcons.FamilyPath("to-do"));
        Assert.True(Base.Service.RequestChecks.IsOwnImagePath(Base.Web.AppIcons.FamilyPath("to-do")!));
        Assert.Null(Base.Web.AppIcons.FamilyPath("no-such-app"));   // no picture: no img that points at a 404, the symbol stays
    }
}
