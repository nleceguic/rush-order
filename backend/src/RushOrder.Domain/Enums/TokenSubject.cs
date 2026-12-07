namespace RushOrder.Domain.Enums;

// Who a refresh token was issued to. Staff and customers live in different tables,
// so the subject decides where the id is looked up and which kind of access token
// a refresh may return.
public enum TokenSubject { Staff, Customer }
