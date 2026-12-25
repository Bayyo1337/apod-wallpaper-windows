namespace APODWallpaper;

internal static class VersionExtensions
{
   extension(Version version)
   {
      internal string ToDisplayString() =>
         version.Build >= 0 ? version.ToString(3) : version.ToString();
   }
}
