namespace RushOrder.Application.Common.Exceptions;

public class BusinessRuleException : Exception
{
    public BusinessRuleException(string message) : base(message) { }

    /// <param name="code">A stable reason clients can tell apart without parsing the message.</param>
    public BusinessRuleException(string message, string code) : base(message) => Code = code;

    public string? Code { get; }
}
