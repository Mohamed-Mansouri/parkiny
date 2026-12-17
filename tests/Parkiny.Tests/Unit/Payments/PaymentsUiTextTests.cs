extern alias client;

using System.Globalization;
using System.Resources;
using client::Parkiny.Client.Resources;
using Parkiny.Shared.Bookings;
using Parkiny.Shared.Payments;

namespace Parkiny.Tests.Unit.Payments;

/// <summary>
/// 005 resource parity (T054): the keys the payment pages build at run time (<c>L[$"Payments_State_{state}"]</c> and
/// the like) can't be found by <c>UiTextTests</c>' search for literal keys, so each value of the enum behind them is
/// checked here in French and in English, together with the information and rate error codes.
/// </summary>
public sealed class PaymentsUiTextTests
{
    private static readonly ResourceManager Texts = new(typeof(UiText));

    public static TheoryData<string> Keys()
    {
        var keys = new List<string>();
        keys.AddRange(Enum.GetNames<PaymentState>().Select(n => $"Payments_State_{n}"));
        keys.AddRange(Enum.GetNames<RefundDisplay>().Where(n => n != nameof(RefundDisplay.None)).Select(n => $"Payments_Refund_{n}"));
        keys.AddRange(Enum.GetNames<BookingStatus>().Select(n => $"BookingStatus_{n}"));
        keys.AddRange(Enum.GetNames<CheckInState>().Select(n => $"CheckInState_{n}"));
        keys.AddRange(["Payments_Info_late_refunded", "Payments_Info_refunded"]);
        keys.AddRange(new[]
        {
            RateRules.Errors.Required, RateRules.Errors.OutOfRange, RateRules.Errors.TypeNotInParking, RateRules.Errors.DuplicateType,
        }.Select(c => $"Payments_RateError_{c}"));
        keys.AddRange(PaymentProblemTypes.All.Select(c => $"Problem_{c}"));
        return new TheoryData<string>(keys.Distinct());
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void A_run_time_key_has_a_text_in_both_languages(string key)
    {
        Assert.False(string.IsNullOrWhiteSpace(Texts.GetString(key, CultureInfo.GetCultureInfo("fr"))), $"fr: {key}");
        Assert.False(string.IsNullOrWhiteSpace(Texts.GetString(key, CultureInfo.GetCultureInfo("en"))), $"en: {key}");
    }
}
