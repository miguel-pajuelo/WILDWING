namespace Wildwing.Environment.Vegetation
{
    public static class RandomExtensions
    {
        /// <summary>Número entre 0 y 1.</summary>
        public static float NextFloat(this System.Random rng) => (float)rng.NextDouble();
    }
}
