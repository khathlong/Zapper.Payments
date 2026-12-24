using Zapper.Payments.Application.Enums.Payments;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Domain.Enums;
using Zapper.Payments.Infrastructure.Helpers.Payments;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class PaymentResponseHelperTests
{
    [TestCase(PaymentStatus.Pending, PaymentStatusView.Processing)]
    [TestCase(PaymentStatus.Submitted, PaymentStatusView.Processing)]
    [TestCase(PaymentStatus.Unknown, PaymentStatusView.Processing)]
    [TestCase(PaymentStatus.Approved, PaymentStatusView.Approved)]
    [TestCase(PaymentStatus.Declined, PaymentStatusView.Declined)]
    [TestCase(PaymentStatus.Failed, PaymentStatusView.Failed)]
    [TestCase(PaymentStatus.Reversed, PaymentStatusView.Reversed)]
    [TestCase(PaymentStatus.PartiallyRefunded, PaymentStatusView.PartiallyRefunded)]
    [TestCase(PaymentStatus.Refunded, PaymentStatusView.Refunded)]
    [Property("Req", "REQ-14")]
    public void ToStatusView_EachInternalStatus_MapsToTheAppStatus(PaymentStatus status, PaymentStatusView expected) =>
        Assert.That(PaymentResponseHelper.ToStatusView(status), Is.EqualTo(expected));

    [Test, Property("Req", "REQ-14")]
    public void ToResponse_FailedWithoutAcmeMessage_ExplainsItself() =>
        Assert.That(
            PaymentResponseHelper.ToResponse(new Payment { Status = PaymentStatus.Failed }).Message,
            Is.EqualTo("We could not process that payment. Please try again."));

    [Test, Property("Req", "DEC-17")]
    public void ToResponse_Payment_ExposesTheOrderNumberAsReference()
    {
        var response = PaymentResponseHelper.ToResponse(new Payment
        {
            OrderNumber = "ZP0000000042",
            Status = PaymentStatus.Declined,
            ClientMessage = "Your bank declined this payment.",
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Reference, Is.EqualTo("ZP0000000042"));
            Assert.That(response.Message, Is.EqualTo("Your bank declined this payment."));
        }
    }
}
