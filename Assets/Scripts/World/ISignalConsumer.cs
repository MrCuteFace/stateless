namespace Stateless.World
{
    /// <summary>Anything a SignalGate can power: doors, fans, heaters, lamps.</summary>
    public interface ISignalConsumer { void SetPowered(bool powered); }
}
