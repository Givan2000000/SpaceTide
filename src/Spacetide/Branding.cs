namespace Spacetide
{
    /// <summary>The app's name and the links it shows (About page).</summary>
    public static class Branding
    {
        public const string AppName = "SpaceTide";
        public const string Tagline = "Everything for your files and drives, in one fast app.";

        public const string RepoUrl = "https://github.com/zitahdev/SpaceTide";
        public const string IssuesUrl = RepoUrl + "/issues";
        public const string SiteUrl = "https://www.spacetide.app";

        /// <summary>The version history, open at this version; its older ones follow below.</summary>
        public static string NewsUrl => NewsIn("en");

        static string Language(string code) => code switch { "en-GB" or "en-CA" => "en", "fr-CA" => "fr", "pt-PT" => "pt", _ => code };

        internal static string SupportIn(string code)
        {
            string language = Language(code).ToLowerInvariant();
            return SiteUrl + (language == "en" ? "" : "/" + language) + "/support";
        }

        internal static string GuideIn(string code)
        {
            string language = Language(code).ToLowerInvariant();
            // An explicit English choice takes precedence over the browser's language.
            return SiteUrl + (language == "en" ? "/guide?lang=en" : "/" + language + "/guide");
        }

        internal static string NewsIn(string code)
        {
            string language = Language(code);
            string file = language == "en" ? "CHANGELOG.md" : "docs/changelog/CHANGELOG." + language + ".md";
            return RepoUrl + "/blob/main/" + file + "#" + typeof(Branding).Assembly.GetName().Version.ToString(3).Replace(".", "");
        }
    }
}
