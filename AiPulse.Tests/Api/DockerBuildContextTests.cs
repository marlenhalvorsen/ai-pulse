namespace AiPulse.Tests.Api;

public class DockerBuildContextTests
{
    [Theory]
    [InlineData("**/bin")]
    [InlineData("**/obj")]
    [InlineData("**/appsettings.Development.json")]
    [InlineData("**/appsettings.Local.json")]
    [InlineData("**/.env*")]
    [InlineData("**/secrets.json")]
    [InlineData("**/*.db")]
    [InlineData("**/*.db-*")]
    public void DockerIgnore_ExcludesLocalArtifactsFromBuildContext(string expectedPattern)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AiPulse.sln")))
            directory = directory.Parent;

        Assert.NotNull(directory);
        var ignoreFile = Path.Combine(directory.FullName, ".dockerignore");
        Assert.True(File.Exists(ignoreFile), "The Docker build context requires a root .dockerignore.");
        Assert.Contains(expectedPattern, File.ReadLines(ignoreFile));
    }
}
