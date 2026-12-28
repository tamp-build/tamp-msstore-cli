namespace Tamp.MicrosoftStoreCli;

/// <summary>
/// Settings for <c>msstore publish &lt;pathOrUrl&gt;</c> — the load-bearing verb. Submits an MSIX
/// (or any recognized project shape's bundle) to the Microsoft Store as a new submission, optionally
/// gated by rollout percentage and flight ring.
/// </summary>
/// <remarks>
/// <para>
/// <b>A package you built yourself</b> (e.g. with Tamp.Msix's <c>Pack</c> verb): use
/// <see cref="SetPackageFile"/> with <see cref="SetAppId"/>. msstore takes the package file as the
/// positional argument: <c>msstore publish app.msix --appId ...</c>.
/// </para>
/// <para>
/// <b>A project msstore recognizes</b> (WinUI, MAUI, Flutter, Electron, ...): use
/// <see cref="SetPathOrUrl"/> with the project root, and <see cref="SetInputDirectory"/> if the
/// packages are not in the default output directory.
/// </para>
/// <para>
/// msstore does not support the first submission of an app from a loose package file. Make the
/// first submission in Partner Center; updates work from there.
/// </para>
/// <para>
/// <c>NoCommit</c> leaves the submission in Partner Center as a draft for human review before
/// publishing. <c>PackageRolloutPercentage</c> phases the rollout to a percentage of users (0-100);
/// for a flight it can be ramped up afterwards with the <c>Flights.Submission.Rollout</c> verbs.
/// </para>
/// </remarks>
public sealed class MsStorePublishSettings : MsStoreSettingsBase
{
    /// <summary>Project root directory or PWA URL (positional argument). Not used when <see cref="PackageFile"/> is set.</summary>
    public string? PathOrUrl { get; set; }

    /// <summary>
    /// Path to a package that is already built: <c>.msix</c>, <c>.msixbundle</c> or <c>.msixupload</c>.
    /// Emitted as the positional argument, in place of <see cref="PathOrUrl"/>.
    /// </summary>
    /// <remarks>
    /// msstore recognizes the package by its extension and compares case-sensitively, so
    /// <c>App.MSIX</c> is not accepted.
    /// </remarks>
    public string? PackageFile { get; set; }

    /// <summary>
    /// Directory that holds the packages of the project at <see cref="PathOrUrl"/>
    /// (<c>--inputDirectory</c>). It must exist. This is a directory, not a package file; for a
    /// single file use <see cref="PackageFile"/>.
    /// </summary>
    public string? InputDirectory { get; set; }

    /// <summary>The same as <see cref="PackageFile"/>. <c>msstore publish</c> has no <c>--inputFile</c> option.</summary>
    [Obsolete("msstore publish has no --inputFile option. Use PackageFile, which passes the package as the positional argument.")]
    public string? InputFile { get => PackageFile; set => PackageFile = value; }

    /// <summary>Override the application ID (<c>--appId</c>). Required only when the project was never initialized via <c>msstore init</c>.</summary>
    public string? AppId { get; set; }

    /// <summary>Leave the submission in draft state — don't commit (<c>--noCommit</c>). Adopters use this for Partner Center UI review before publishing.</summary>
    public bool NoCommit { get; set; }

    /// <summary>Specifies a flight ID for ring/insider rollouts (<c>--flightId</c>).</summary>
    public string? FlightId { get; set; }

    /// <summary>Rollout percentage 0-100 (<c>--packageRolloutPercentage</c>). Validated at <c>ToCommandPlan</c> time.</summary>
    public int? PackageRolloutPercentage { get; set; }

    public MsStorePublishSettings SetPathOrUrl(string p) { PathOrUrl = p; return this; }
    /// <summary>Publish a package that is already built. Sets <see cref="PackageFile"/>.</summary>
    public MsStorePublishSettings SetPackageFile(string path) { PackageFile = path; return this; }
    /// <summary>Take the packages of the project from this directory. Sets <see cref="InputDirectory"/>.</summary>
    public MsStorePublishSettings SetInputDirectory(string path) { InputDirectory = path; return this; }
    /// <summary>The same as <see cref="SetPackageFile"/>.</summary>
    [Obsolete("msstore publish has no --inputFile option. Use SetPackageFile, which passes the package as the positional argument.")]
    public MsStorePublishSettings SetInputFile(string path) => SetPackageFile(path);
    public MsStorePublishSettings SetAppId(string id) { AppId = id; return this; }
    public MsStorePublishSettings SetNoCommit(bool v = true) { NoCommit = v; return this; }
    public MsStorePublishSettings SetFlightId(string id) { FlightId = id; return this; }
    public MsStorePublishSettings SetPackageRolloutPercentage(int pct) { PackageRolloutPercentage = pct; return this; }
    public MsStorePublishSettings SetVerbose(bool v = true) { Verbose = v; return this; }
    public MsStorePublishSettings SetWorkingDirectory(string? cwd) { WorkingDirectory = cwd; return this; }
    public MsStorePublishSettings SetEnvironmentVariable(string name, string value) { EnvironmentVariables[name] = value; return this; }

    protected override IEnumerable<string> Verb => new[] { "publish" };

    protected override void AppendArguments(List<string> args)
    {
        // msstore takes one positional: a package file, a project root or a PWA URL.
        var target = string.IsNullOrEmpty(PackageFile) ? PathOrUrl : PackageFile;
        if (string.IsNullOrEmpty(target))
            throw new InvalidOperationException(
                "`msstore publish` needs PackageFile (a built .msix, .msixbundle or .msixupload) or PathOrUrl (the project root, or a PWA URL).");
        if (PackageRolloutPercentage is < 0 or > 100)
            throw new InvalidOperationException(
                $"PackageRolloutPercentage must be between 0 and 100; got {PackageRolloutPercentage}.");

        args.Add(target);
        if (!string.IsNullOrEmpty(InputDirectory)) { args.Add("--inputDirectory"); args.Add(InputDirectory!); }
        if (!string.IsNullOrEmpty(AppId)) { args.Add("--appId"); args.Add(AppId!); }
        if (NoCommit) args.Add("--noCommit");
        if (!string.IsNullOrEmpty(FlightId)) { args.Add("--flightId"); args.Add(FlightId!); }
        if (PackageRolloutPercentage is int pct) { args.Add("--packageRolloutPercentage"); args.Add(pct.ToString()); }
    }
}
