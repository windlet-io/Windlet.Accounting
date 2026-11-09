namespace Domain.Services;

/// <summary>
/// A workspace's id is minted by the platform, never a Hanko id and never an id the caller chose: a UUID, written in lower case,
/// which is the stream's key. The name is what its people read. Its bounds, shared by the aggregate and its tests: the edge
/// says the same numbers in words; here they are the last line.
/// </summary>
public static class Workspaces
{
    public const int NameMaxLength = 80;
    /// <summary>People in one workspace, the owner included.</summary>
    public const int MaxMembers = 50;
    /// <summary>Invitations waiting at once in one workspace.</summary>
    public const int MaxPendingInvitations = 50;
    /// <summary>How long an invitation waits for an answer.</summary>
    public static readonly TimeSpan InvitationTtl = TimeSpan.FromDays(14);
    /// <summary>The role a person is invited with and joins with.</summary>
    public const string MemberRole = "member";
    /// <summary>The role the owner may give a member, and take back: what it opens is the edge's catalogue of permissions.</summary>
    public const string AdminRole = "admin";

    /// <summary>The roles set-member-role gives. The owner's is given only by handing the workspace over.</summary>
    public static bool IsAssignable(string? role) => role is MemberRole or AdminRole;

    /// <summary>A person's id as the read model keys it: their account's id, trimmed and lowercased; null when blank.</summary>
    public static string? Person(string? id) => string.IsNullOrWhiteSpace(id) ? null : id.Trim().ToLowerInvariant();

    /// <summary>True for a non-empty UUID written the one way the platform writes it: lower case, hyphenated.</summary>
    public static bool IsCanonicalId(string? s) =>
        s is not null && Guid.TryParseExact(s, "D", out var id) && id != Guid.Empty && string.Equals(s, id.ToString("D"), StringComparison.Ordinal);

    /// <summary>The canonical form of an id the edge minted, or null when it is not a UUID at all.</summary>
    public static string? CanonicalId(string? s) =>
        s is not null && Guid.TryParse(s.Trim(), out var id) && id != Guid.Empty ? id.ToString("D") : null;
}
