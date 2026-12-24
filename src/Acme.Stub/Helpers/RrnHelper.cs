namespace Acme.Stub.Helpers;

public static class RrnHelper
{
    /// <summary>The retrieval reference number: the first 12 characters of the order number.</summary>
    public static string Rrn(string orderNumber) => orderNumber.Length > 12 ? orderNumber[..12] : orderNumber;
}
