using Bzb.Domain.Models;

namespace Bzb.Application.Bindings;

public static class PeripheralBindingManager
{
    public static IReadOnlyList<PeripheralSlotBinding> Bind(
        IReadOnlyList<PeripheralSlotBinding> currentBindings,
        PeripheralSlotType slot,
        string peripheralId,
        string? peripheralName)
    {
        ArgumentNullException.ThrowIfNull(currentBindings);

        if (string.IsNullOrWhiteSpace(peripheralId))
        {
            throw new ArgumentException("O identificador do periférico não pode ser vazio.", nameof(peripheralId));
        }

        string normalizedId = peripheralId.Trim();
        string? normalizedName = string.IsNullOrWhiteSpace(peripheralName) ? null : peripheralName.Trim();

        List<PeripheralSlotBinding> updated = new(currentBindings.Count);
        bool slotFound = false;

        foreach (PeripheralSlotBinding binding in currentBindings)
        {
            if (binding.Slot == slot)
            {
                slotFound = true;
                updated.Add(binding with
                {
                    PeripheralId = normalizedId,
                    LastKnownName = normalizedName
                });
            }
            else if (string.Equals(binding.PeripheralId, normalizedId, StringComparison.Ordinal))
            {
                updated.Add(binding with
                {
                    PeripheralId = null,
                    LastKnownName = null
                });
            }
            else
            {
                updated.Add(binding);
            }
        }

        if (!slotFound)
        {
            throw new InvalidOperationException($"Slot '{slot}' não encontrado na lista de vínculos.");
        }

        return updated;
    }

    public static IReadOnlyList<PeripheralSlotBinding> UnbindSlot(
        IReadOnlyList<PeripheralSlotBinding> currentBindings,
        PeripheralSlotType slot)
    {
        ArgumentNullException.ThrowIfNull(currentBindings);

        List<PeripheralSlotBinding> updated = new(currentBindings.Count);
        foreach (PeripheralSlotBinding binding in currentBindings)
        {
            updated.Add(binding.Slot == slot
                ? binding with { PeripheralId = null, LastKnownName = null }
                : binding);
        }

        return updated;
    }

    public static IReadOnlyList<PeripheralSlotBinding> UnbindAll(
        IReadOnlyList<PeripheralSlotBinding> currentBindings)
    {
        ArgumentNullException.ThrowIfNull(currentBindings);

        List<PeripheralSlotBinding> updated = new(currentBindings.Count);
        foreach (PeripheralSlotBinding binding in currentBindings)
        {
            updated.Add(binding with { PeripheralId = null, LastKnownName = null });
        }

        return updated;
    }
}
