namespace Bzb.Domain.Models;

public enum ConnectionType
{
    BluetoothLe = 1,
    UsbDongle = 2
}

public enum BatteryReadStatus
{
    Available = 1,
    Unsupported = 2,
    Disconnected = 3,
    ReadError = 4
}

public enum BatteryLevelState
{
    Critical = 1,
    Low = 2,
    Normal = 3,
    Full = 4
}
