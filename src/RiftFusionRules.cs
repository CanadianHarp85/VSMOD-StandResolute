using System;

namespace StandResolute
{
    /// <summary>Shared rift identity and ordered fusion rules. The legacy bottle state
    /// "rift" remains the canonical stored identifier for a Rusted Rift.</summary>
    public enum RiftKind : byte { Rusted = 0, Resolute = 1, Sanzu = 2 }

    public static class RiftFusionRules
    {
        public const string RustedBottleCode = "standresolute:enlightenedbottle-rift";
        public const string ResoluteBottleCode = "standresolute:enlightenedbottle-resolute";
        public const string SanzuBottleCode = "standresolute:enlightenedbottle-sanzu";
        public const string EmptyBottleCode = "standresolute:enlightenedbottle-empty";

        public static bool TryFuse(RiftKind placed, RiftKind incoming, out RiftKind result)
        {
            result = placed;
            if (placed != RiftKind.Resolute || incoming != RiftKind.Rusted) return false;
            result = RiftKind.Sanzu;
            return true;
        }

        public static bool CanPowerTransplanar(RiftKind kind) => kind == RiftKind.Sanzu;

        public static string BottleCode(RiftKind kind) => kind switch
        {
            RiftKind.Rusted => RustedBottleCode,
            RiftKind.Resolute => ResoluteBottleCode,
            RiftKind.Sanzu => SanzuBottleCode,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static bool TryGetBottleKind(string code, out RiftKind kind)
        {
            kind = RiftKind.Rusted;
            switch (code)
            {
                case RustedBottleCode: return true;
                case ResoluteBottleCode: kind = RiftKind.Resolute; return true;
                case SanzuBottleCode: kind = RiftKind.Sanzu; return true;
                default: return false;
            }
        }
    }
}
