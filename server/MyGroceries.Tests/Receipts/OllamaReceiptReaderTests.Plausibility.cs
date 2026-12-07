using FluentAssertions;
using MyGroceries.Features.Receipts.Domain;
using MyGroceries.Features.Receipts.Services;

namespace MyGroceries.Tests.Receipts;

// Values the vision model misreads as money (loyalty points, tax lines, totals) must not reach the reading.
// Same reader and stub as the rest of the class; the canned answers reproduce real failures with made-up digits.
public sealed partial class OllamaReceiptReaderTests
{
    private static async Task<ParsedReceipt> ReadReceiptAsync(string json)
    {
        var (reading, _) = await ReadAsync(Answer(json));
        reading.Failure.Should().BeNull();
        return reading.Receipt!;
    }

    [Theory]
    [InlineData("500")]
    [InlineData("-500")]
    public async Task A_points_amount_larger_than_the_line_price_is_dropped_from_the_adjustment(string amount)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "lines": [ { "text": "LOAD and SHOP", "quantity": 1, "price": 12.99,
                "adjustment": { "kind": "discount", "text": "POINTS", "amount": {{amount}} } } ], "total": 12.99 }
            """);

        receipt.Lines.Should().Equal(new ReceiptLine("LOAD and SHOP", 1m, 12.99m, null));
    }

    [Fact]
    public async Task An_adjustment_equal_to_the_line_price_is_dropped()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "MILK", "quantity": 1, "price": 4.00,
                "adjustment": { "kind": "discount", "text": "RABAIS", "amount": -4.00 } } ], "total": 4.00 }
            """);

        receipt.Lines.Single().Adjustment.Should().BeNull();
    }

    [Fact]
    public async Task A_discount_smaller_than_the_line_price_is_kept()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "ROAST", "quantity": 1, "price": 33.00,
                "adjustment": { "kind": "discount", "text": "RABAIS", "amount": -6.00 } } ], "total": 27.00 }
            """);

        receipt.Lines.Single().Adjustment.Should().Be(new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, "RABAIS", -6.00m));
    }

    [Fact]
    public async Task An_adjustment_is_kept_when_the_line_price_was_not_read()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "ROAST", "quantity": 1, "price": null,
                "adjustment": { "kind": "discount", "text": "RABAIS", "amount": -6.00 } } ], "total": 27.00 }
            """);

        receipt.Lines.Single().Adjustment.Should().NotBeNull();
    }

    [Theory]
    [InlineData("F=T.P.S 5%")]
    [InlineData("TPS")]
    [InlineData("t.v.q 9.975%")]
    [InlineData("Taxe fédérale")]
    [InlineData("GST 5%")]
    [InlineData("QST")]
    [InlineData("HST 15%")]
    [InlineData("TVH")]
    [InlineData("Sales tax")]
    public async Task An_adjustment_naming_a_tax_is_dropped(string text)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "lines": [ { "text": "BREAD", "quantity": 1, "price": 30.00,
                "adjustment": { "kind": "discount", "text": "{{text}}", "amount": -1.50 } } ], "total": 30.00 }
            """);

        receipt.Lines.Single().Adjustment.Should().BeNull();
    }

    [Fact]
    public async Task An_adjustment_whose_text_only_contains_a_tax_name_inside_a_word_is_kept()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "BREAD", "quantity": 1, "price": 30.00,
                "adjustment": { "kind": "discount", "text": "TAXIDERMY COUPON", "amount": -1.50 } } ], "total": 28.50 }
            """);

        receipt.Lines.Single().Adjustment.Should().NotBeNull();
    }

    [Fact]
    public async Task Total_and_subtotal_lines_are_dropped_when_there_are_several_lines()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [
                { "text": "MILK", "quantity": 1, "price": 4.00, "adjustment": null },
                { "text": "EGGS", "quantity": 1, "price": 6.00, "adjustment": null },
                { "text": "SOUS-TOTAL", "quantity": 1, "price": 10.00, "adjustment": null },
                { "text": "TOTAL", "quantity": 1, "price": 11.50, "adjustment": null },
                { "text": "POINTS OBTENUS", "quantity": 1, "price": 1500, "adjustment": null } ],
              "subtotal": 10.00, "total": 11.50 }
            """);

        receipt.Lines.Select(l => l.Text).Should().Equal("MILK", "EGGS");
    }

    [Fact]
    public async Task A_line_above_the_subtotal_is_dropped_when_there_is_no_total()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [
                { "text": "MILK", "quantity": 1, "price": 4.00, "adjustment": null },
                { "text": "EGGS", "quantity": 1, "price": 6.00, "adjustment": null },
                { "text": "POINTS", "quantity": 1, "price": 1500, "adjustment": null } ],
              "subtotal": 10.00, "total": null }
            """);

        receipt.Lines.Select(l => l.Text).Should().Equal("MILK", "EGGS");
    }

    [Fact]
    public async Task A_single_line_priced_like_the_total_is_kept()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "GAS", "quantity": 1, "price": 40.00, "adjustment": null } ], "total": 40.00 }
            """);

        receipt.Lines.Should().Equal(new ReceiptLine("GAS", 1m, 40.00m, null));
    }

    [Fact]
    public async Task Two_lines_summing_to_the_total_are_kept()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [
                { "text": "MILK", "quantity": 1, "price": 4.00, "adjustment": null },
                { "text": "EGGS", "quantity": 1, "price": 6.00, "adjustment": null } ],
              "total": 10.00 }
            """);

        receipt.Lines.Should().HaveCount(2);
    }

    [Fact]
    public async Task Lines_are_not_judged_when_no_total_or_subtotal_was_read()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [
                { "text": "MILK", "quantity": 1, "price": 4.00, "adjustment": null },
                { "text": "EGGS", "quantity": 1, "price": 600.00, "adjustment": null } ],
              "subtotal": null, "total": null }
            """);

        receipt.Lines.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("PC Optimum points")]
    [InlineData("bonus pts")]
    [InlineData("OPTIMUM")]
    public async Task An_adjustment_naming_points_is_dropped(string text)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "lines": [ { "text": "CEREAL", "quantity": 1, "price": 4.97,
                "adjustment": { "kind": "discount", "text": "{{text}}", "amount": -0.99 } } ], "total": 4.97 }
            """);

        receipt.Lines.Single().Adjustment.Should().BeNull();
    }

    [Fact]
    public async Task An_adjustment_naming_taxes_is_dropped()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "CEREAL", "quantity": 1, "price": 4.97,
                "adjustment": { "kind": "discount", "text": "TAXES", "amount": -0.50 } } ], "total": 4.97 }
            """);

        receipt.Lines.Single().Adjustment.Should().BeNull();
    }

    [Fact]
    public async Task An_adjustment_whose_text_only_contains_a_points_word_inside_another_word_is_kept()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "CEREAL", "quantity": 1, "price": 4.97,
                "adjustment": { "kind": "discount", "text": "SPOINTS OFF", "amount": -0.50 } } ], "total": 4.47 }
            """);

        receipt.Lines.Single().Adjustment.Should().NotBeNull();
    }

    [Fact]
    public async Task A_lone_priced_line_is_kept_next_to_a_zero_priced_line()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [
                { "text": "GAS", "quantity": 1, "price": 40.00, "adjustment": null },
                { "text": "NOTE", "quantity": 1, "price": 0.00, "adjustment": null } ],
              "subtotal": 40.00, "total": 40.00 }
            """);

        receipt.Lines.Select(l => l.Text).Should().Equal("GAS", "NOTE");
    }

    [Theory]
    [InlineData("8955887888888888", "12.00")]
    [InlineData("-0.50", "12.00")]
    public async Task A_tax_that_is_negative_or_larger_than_the_total_is_dropped(string amount, string total)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "lines": [ { "text": "MILK", "quantity": 1, "price": 12.00, "adjustment": null } ],
              "taxes": [ { "name": "TVQ", "amount": {{amount}} }, { "name": "TPS", "amount": 0.60 } ], "total": {{total}} }
            """);

        receipt.Taxes.Should().Equal(new ReceiptTax("TPS", 0.60m));
    }

    [Fact]
    public async Task A_tax_is_checked_against_the_subtotal_when_there_is_no_total()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "MILK", "quantity": 1, "price": 12.00, "adjustment": null } ],
              "taxes": [ { "name": "TPS", "amount": 99.00 } ], "subtotal": 12.00, "total": null }
            """);

        receipt.Taxes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_zero_tax_is_kept()
    {
        var receipt = await ReadReceiptAsync("""
            { "lines": [ { "text": "MILK", "quantity": 1, "price": 12.00, "adjustment": null } ],
              "taxes": [ { "name": "TPS", "amount": 0.00 } ], "total": 12.00 }
            """);

        receipt.Taxes.Should().Equal(new ReceiptTax("TPS", 0m));
    }

    [Theory]
    [InlineData("30669")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("100.5")]
    public async Task An_implausible_quantity_is_dropped(string quantity)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "lines": [ { "text": "MILK", "quantity": {{quantity}}, "price": 4.00, "adjustment": null } ], "total": 4.00 }
            """);

        receipt.Lines.Single().Quantity.Should().BeNull();
    }

    [Theory]
    [InlineData("1.055")]
    [InlineData("100")]
    public async Task A_plausible_quantity_is_kept(string quantity)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "lines": [ { "text": "CHEESE", "quantity": {{quantity}}, "price": 4.00, "adjustment": null } ], "total": 4.00 }
            """);

        receipt.Lines.Single().Quantity.Should().Be(decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("null")]
    [InlineData(" NULL ")]
    public async Task The_text_null_is_not_a_store_name_address_or_adjustment_text(string text)
    {
        var receipt = await ReadReceiptAsync($$"""
            { "store": { "name": "{{text}}", "address": "{{text}}" },
              "lines": [ { "text": "ROAST", "quantity": 1, "price": 33.00,
                "adjustment": { "kind": "discount", "text": "{{text}}", "amount": -6.00 } } ], "total": 27.00 }
            """);

        receipt.Store.Should().Be(new ReceiptStoreHeader(null, null));
        receipt.Lines.Single().Adjustment.Should().Be(new ReceiptAdjustment(ReceiptAdjustmentKind.Discount, null, -6.00m));
    }

    [Fact]
    public async Task A_receipt_left_with_no_lines_and_no_total_after_the_rules_is_unreadable()
    {
        // A line with no text is never kept, and with no total there is nothing left to read.
        var (reading, _) = await ReadAsync(Answer("""{ "lines": [ { "text": "  ", "quantity": 1, "price": 1, "adjustment": null } ], "total": null }"""));

        reading.Failure.Should().Be(ReceiptReadFailure.Unreadable);
    }

    [Fact]
    public async Task The_date_is_not_touched_by_the_rules()
    {
        var receipt = await ReadReceiptAsync("""
            { "date": "2026-11-30", "lines": [ { "text": "MILK", "quantity": 1, "price": 4.00, "adjustment": null } ], "total": 4.00 }
            """);

        receipt.Date.Should().Be(new DateOnly(2026, 11, 30));
    }
}
