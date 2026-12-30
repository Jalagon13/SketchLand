namespace SketchLand
{
    /// <summary>World-coordinate operations over shared chunk storage. Each layer has its own events and mining progress.</summary>
    public sealed class TileSystem
    {
        public ChunkGrid Chunks { get; }
        public TileLayer Foreground { get; }
        public TileLayer Background { get; }

        public TileSystem(ChunkGrid chunks)
        {
            Chunks = chunks;
            Foreground = new TileLayer(chunks, WorldManager.LayerType.Foreground);
            Background = new TileLayer(chunks, WorldManager.LayerType.Background);
        }

        public TileLayer GetLayer(WorldManager.LayerType layer) =>
            layer == WorldManager.LayerType.Foreground ? Foreground : Background;

        public TileData GetForeground(int x, int y) => Foreground.GetTileData(x, y);
        public TileData GetBackground(int x, int y) => Background.GetTileData(x, y);

        internal void RestoreExpiredBreakProgress(double now, float delay)
        {
            Foreground.RestoreExpiredBreakProgress(now, delay);
            Background.RestoreExpiredBreakProgress(now, delay);
        }
    }
}
