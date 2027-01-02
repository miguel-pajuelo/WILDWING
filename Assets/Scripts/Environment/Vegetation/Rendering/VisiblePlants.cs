namespace Wildwing.Environment.Vegetation
{
    /// <summary>Plantas de un modelo que hay que dibujar en este fotograma, separadas según cómo se dibujan.</summary>
    public class VisiblePlants
    {
        /// <summary>Con malla real, por nivel de detalle.</summary>
        public InstanceBuffer[] Near { get; } = new InstanceBuffer[PlantPart.DetailLevels];
        /// <summary>Proyectan sombra (se dibujan solo en el mapa de sombras).</summary>
        public InstanceBuffer Shadow { get; } = new InstanceBuffer();
        /// <summary>Como impostor.</summary>
        public InstanceBuffer Far { get; } = new InstanceBuffer();

        public VisiblePlants()
        {
            for (int i = 0; i < Near.Length; i++) Near[i] = new InstanceBuffer();
        }

        public void Clear()
        {
            foreach (InstanceBuffer buffer in Near) buffer.Clear();
            Shadow.Clear();
            Far.Clear();
        }
    }
}
