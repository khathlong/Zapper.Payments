using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Zapper.Payments.Application.Models.Payments;

namespace Zapper.Payments.UnitTests.Application;

/// <summary>The rules declared on the request; the API tests show that they run.</summary>
[TestFixture]
public sealed class SubmitPaymentRequestValidationTests
{
    [TestCase("AppPaymentId", "app-7f3c9e1a_X", true)]
    [TestCase("AppPaymentId", "", false)]
    [TestCase("AppPaymentId", "has space", false)]
    [TestCase("AppPaymentId", "65", false)]
    [TestCase("CustomerId", "cust-001", true)]
    [TestCase("CustomerId", "cust/001", false)]
    [TestCase("SubMerchantId", "ZAP0004182", true)]
    [TestCase("SubMerchantId", "ZAP-004182", false)]
    [TestCase("SubMerchantId", "ZAP0004182000000", false)]
    [Property("Req", "REQ-12")]
    public void Text_field_rules(string field, string value, bool valid)
    {
        // "65" stands for a value one character over the limit.
        var input = value == "65" ? new string('a', 65) : value;

        Assert.That(IsValid(field, input), Is.EqualTo(valid));
    }

    [TestCase(0L, false)]
    [TestCase(-1L, false)]
    [TestCase(1L, true)]
    [TestCase(100_000_000L, true)]
    [TestCase(100_000_001L, false)]
    [Property("Req", "REQ-12")]
    public void Amount_rules(long amount, bool valid) => Assert.That(IsValid("Amount", amount), Is.EqualTo(valid));

    private static bool IsValid(string field, object value) => typeof(SubmitPaymentRequest)
        .GetConstructors()
        .Single()
        .GetParameters()
        .Single(parameter => parameter.Name == field)
        .GetCustomAttributes<ValidationAttribute>()
        .All(rule => rule.IsValid(value));
}
