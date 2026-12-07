namespace RushOrder.Application.Common.Exceptions;

/// <summary>
/// A rule violation whose response must survive the failure: what the handler changed before
/// throwing is committed instead of rolled back, as when a reused refresh token revokes its
/// whole family.
/// </summary>
public sealed class CommittedBusinessRuleException : BusinessRuleException
{
    public CommittedBusinessRuleException(string message) : base(message) { }
}
