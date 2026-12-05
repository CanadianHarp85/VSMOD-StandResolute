using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace StandResolute
{
    /// <summary>
    /// The wings are added as a shape overlay. Overlays only merge keyframes into animations the
    /// body shape already has, so this adds the wings' own animations (like "hover") to the shape.
    /// </summary>
    public class EntityBehaviorValkoyevWings : EntityBehavior
    {
        static readonly AssetLocation WingShape = new AssetLocation("standresolute", "shapes/entity/valkoyev-wings.json");

        public EntityBehaviorValkoyevWings(Entity entity) : base(entity) { }

        public override string PropertyName() => "standresolute.valkoyevwings";

        public override void OnTesselation(ref Shape entityShape, string shapePathForLogging, ref bool shapeIsCloned, ref string[] willDeleteElements)
        {
            Shape wings = entity.Api.Assets.TryGet(WingShape)?.ToObject<Shape>();
            if (wings?.Animations == null) return;

            var existing = entityShape.Animations ?? new Animation[0];
            var missing = wings.Animations.Where(a => !existing.Any(e => e.Code == a.Code)).ToArray();
            if (missing.Length == 0) return;

            if (!shapeIsCloned)
            {
                entityShape = entityShape.Clone();
                shapeIsCloned = true;
                existing = entityShape.Animations ?? new Animation[0];
            }
            entityShape.Animations = existing.Concat(missing).ToArray();
        }
    }
}
