using System;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace StandResolute;

public sealed class IridiumOutcrops : ModSystem
{
    private const int MinimumY = 141;
    private const int Size = 32;
    private ICoreServerAPI api;
    private int ore;
    private int seed;

    public override void StartServerSide(ICoreServerAPI server)
    {
        api = server;
        server.Event.InitWorldGenerator(Initialize, "standard");
        server.Event.ChunkColumnGeneration(Generate, EnumWorldGenPass.Vegetation, "standard");
    }

    private void Initialize()
    {
        ore = api.World.GetBlock(new AssetLocation("standresolute:iridiumore"))?.Id ?? 0;
        seed = api.World.Seed;
    }

    private void Generate(IChunkColumnGenerateRequest request)
    {
        var chunks = request.Chunks;
        if (ore == 0 || chunks.Length * Size <= MinimumY || chunks[0].MapChunk.YMax < MinimumY) return;

        var random = new Random(unchecked(seed ^ request.ChunkX * 73856093 ^ request.ChunkZ * 19349663));
        if (random.Next(90) != 0) return;
        var height = chunks[0].MapChunk.WorldGenTerrainHeightMap;
        int start = random.Next(30 * 30);
        (int X, int Y, int Z)? cave = null;
        for (int i = 0; i < 30 * 30; i++)
        {
            int cell = (start + i) % (30 * 30);
            int x = 1 + cell % 30, z = 1 + cell / 30;
            int top = Math.Min(chunks.Length * Size - 2, height[z * Size + x]);
            for (int y = top; y >= MinimumY; y--)
            {
                if (!Stone(x, y, z) || !Exposed(x, y, z, out bool outside)) continue;
                if (outside)
                {
                    Place(x, y, z);
                    return;
                }
                cave ??= (x, y, z);
            }
        }
        if (cave is { } fallback) Place(fallback.X, fallback.Y, fallback.Z);

        int Index(int x, int y, int z) => ((y % Size) * Size + z) * Size + x;
        int Block(int x, int y, int z) => chunks[y / Size].Data.GetBlockIdUnsafe(Index(x, y, z));
        bool Stone(int x, int y, int z)
        {
            var block = api.World.Blocks[Block(x, y, z)];
            return block.Code.Domain == "game" && block.Code.Path.StartsWith("rock-", StringComparison.Ordinal);
        }
        bool Exposed(int x, int y, int z, out bool outside)
        {
            bool air = false;
            outside = false;
            foreach (var face in Vintagestory.API.MathTools.BlockFacing.ALLFACES)
            {
                var offset = face.Normali;
                int nx = x + offset.X, ny = y + offset.Y, nz = z + offset.Z;
                if (Block(nx, ny, nz) != 0 || chunks[ny / Size].Data.GetFluid(Index(nx, ny, nz)) != 0) continue;
                air = true;
                if (ny > height[nz * Size + nx]) outside = true;
            }
            return air;
        }
        void Place(int x, int y, int z)
        {
            chunks[y / Size].Data.SetBlockUnsafe(Index(x, y, z), ore);
            foreach (var face in Vintagestory.API.MathTools.BlockFacing.ALLFACES)
            {
                if (random.Next(3) != 0) continue;
                var offset = face.Normali;
                int nx = x + offset.X, ny = y + offset.Y, nz = z + offset.Z;
                if (ny < MinimumY || !Stone(nx, ny, nz)) continue;
                chunks[ny / Size].Data.SetBlockUnsafe(Index(nx, ny, nz), ore);
            }
        }
    }
}
