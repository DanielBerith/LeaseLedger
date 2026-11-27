namespace LeaseLedger.Application.Common;

/// <summary>
/// Who is making changes in the current scope; recorded on every audit entry.
/// There are no user accounts yet, so API calls are recorded as "api" and background work
/// sets a "system:…" name. When authentication arrives, set the signed-in user here.
/// </summary>
public sealed class ActorContext
{
    public const string Api = "api";

    public string Name { get; private set; } = Api;

    public void Set(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }
}
