namespace Bzb.Domain.Models;

public readonly record struct PeripheralId
{
    public string Value { get; }

    private PeripheralId(string value)
    {
        Value = value;
    }

    public static PeripheralId Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("O identificador do periférico não pode ser vazio.", nameof(value));
        }

        return new PeripheralId(value.Trim());
    }

    public override string ToString() => Value;
}
