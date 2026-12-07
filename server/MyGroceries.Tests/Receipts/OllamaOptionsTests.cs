using FluentAssertions;
using MyGroceries.Features.Receipts.Services;

namespace MyGroceries.Tests.Receipts;

public sealed class OllamaOptionsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_context_length_that_is_not_positive_is_refused_naming_the_setting(int contextLength)
    {
        var options = new OllamaOptions { Url = "http://ollama:11434", ContextLength = contextLength };

        var validate = options.EnsureValid;

        validate.Should().Throw<InvalidOperationException>().WithMessage("*Ollama:ContextLength*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void An_answer_length_that_is_not_positive_is_refused_naming_the_setting(int answerLength)
    {
        var options = new OllamaOptions { Url = "http://ollama:11434", AnswerLength = answerLength };

        var validate = options.EnsureValid;

        validate.Should().Throw<InvalidOperationException>().WithMessage("*Ollama:AnswerLength*");
    }

    [Fact]
    public void The_default_context_length_is_accepted()
    {
        var validate = new OllamaOptions { Url = "http://ollama:11434" }.EnsureValid;

        validate.Should().NotThrow();
    }
}
