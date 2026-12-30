using Bzb.Application.Bindings;
using Bzb.Application.Configuration;
using Bzb.Domain.Models;
using Xunit;

namespace Bzb.Application.Tests;

public sealed class PeripheralBindingManagerTests
{
    [Fact]
    public void Bind_AssignsPeripheralToTargetSlot()
    {
        IReadOnlyList<PeripheralSlotBinding> initial = AppConfigurationDefaults.CreateInitial().DeviceBindings;

        IReadOnlyList<PeripheralSlotBinding> updated = PeripheralBindingManager.Bind(
            initial,
            PeripheralSlotType.Headset,
            "ble-headset-1",
            "HyperX Cloud");

        PeripheralSlotBinding headset = updated.Single(b => b.Slot == PeripheralSlotType.Headset);
        Assert.Equal("ble-headset-1", headset.PeripheralId);
        Assert.Equal("HyperX Cloud", headset.LastKnownName);
    }

    [Fact]
    public void Bind_SamePeripheralToAnotherSlot_MovesBindingWithoutDuplicating()
    {
        IReadOnlyList<PeripheralSlotBinding> initial = AppConfigurationDefaults.CreateInitial().DeviceBindings;
        IReadOnlyList<PeripheralSlotBinding> step1 = PeripheralBindingManager.Bind(
            initial,
            PeripheralSlotType.Mouse,
            "dev-1",
            "Device 1");

        IReadOnlyList<PeripheralSlotBinding> step2 = PeripheralBindingManager.Bind(
            step1,
            PeripheralSlotType.Headset,
            "dev-1",
            "Device 1");

        Assert.Null(step2.Single(b => b.Slot == PeripheralSlotType.Mouse).PeripheralId);
        Assert.Equal("dev-1", step2.Single(b => b.Slot == PeripheralSlotType.Headset).PeripheralId);
    }

    [Fact]
    public void UnbindSlot_ClearsOnlyTargetSlot()
    {
        IReadOnlyList<PeripheralSlotBinding> bindings = AppConfigurationDefaults.CreateInitial().DeviceBindings;
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Mouse, "mouse-1", "Logitech");
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Headset, "headset-1", "Sony");

        IReadOnlyList<PeripheralSlotBinding> updated = PeripheralBindingManager.UnbindSlot(bindings, PeripheralSlotType.Mouse);

        PeripheralSlotBinding mouse = updated.Single(b => b.Slot == PeripheralSlotType.Mouse);
        PeripheralSlotBinding headset = updated.Single(b => b.Slot == PeripheralSlotType.Headset);

        Assert.Null(mouse.PeripheralId);
        Assert.Null(mouse.LastKnownName);
        Assert.Equal("headset-1", headset.PeripheralId);
    }

    [Fact]
    public void UnbindAll_ClearsAllSlots()
    {
        IReadOnlyList<PeripheralSlotBinding> bindings = AppConfigurationDefaults.CreateInitial().DeviceBindings;
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Mouse, "mouse-1", "Logitech");
        bindings = PeripheralBindingManager.Bind(bindings, PeripheralSlotType.Keyboard, "kb-1", "Keychron");

        IReadOnlyList<PeripheralSlotBinding> updated = PeripheralBindingManager.UnbindAll(bindings);

        Assert.All(updated, b => Assert.Null(b.PeripheralId));
    }
}
