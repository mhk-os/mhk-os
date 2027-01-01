namespace MHK.Karts
{
    /// <summary>Anything that controls a kart.</summary>
    public interface IKartDriver
    {
        /// <summary>Called once per physics tick, before the kart moves.</summary>
        void UpdateInput(Kart kart, ref KartInput input);
    }
}
