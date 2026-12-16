using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace HowFrame
{
    public readonly record struct RayHit(Vector3 Point, Vector3 Normal, float Distance, Node3D Collider);

    /// <summary>3D 射线检测。屏幕坐标版本使用当前激活的相机。请在 _PhysicsProcess 或主线程里调用。</summary>
    public static class RayManager
    {
        public static uint DefaultMask = uint.MaxValue;

        private static World3D World => HowRoot.Tree.Root.FindWorld3D();
        private static Camera3D Camera => HowRoot.Tree.Root.GetCamera3D();

        public static RayHit? Raycast(Vector3 origin, Vector3 direction, float maxDistance, bool hitAreas = false)
            => Cast(origin, direction, maxDistance, hitAreas, new Godot.Collections.Array<Rid>(), out _);

        /// <summary>由近到远返回全部命中</summary>
        public static List<RayHit> RaycastAll(Vector3 origin, Vector3 direction, float maxDistance, bool hitAreas = false)
        {
            var hits = new List<RayHit>();
            var exclude = new Godot.Collections.Array<Rid>();
            while (Cast(origin, direction, maxDistance, hitAreas, exclude, out var rid) is { } hit)
            {
                hits.Add(hit);
                exclude.Add(rid);
            }
            return hits;
        }

        public static RayHit? RaycastWithTag(Vector3 origin, Vector3 direction, float maxDistance, string tag)
        {
            foreach (var hit in RaycastAll(origin, direction, maxDistance))
                if (hit.Collider.IsInGroup(tag)) return hit;
            return null;
        }

        public static List<RayHit> RaycastAllWithTag(Vector3 origin, Vector3 direction, float maxDistance, string tag)
            => RaycastAll(origin, direction, maxDistance).Where(hit => hit.Collider.IsInGroup(tag)).ToList();

        public static RayHit? Raycast(Vector2 screenPoint, float maxDistance, bool hitAreas = false)
            => Camera is { } camera ? Raycast(camera.ProjectRayOrigin(screenPoint), camera.ProjectRayNormal(screenPoint), maxDistance, hitAreas) : null;

        public static List<RayHit> RaycastAll(Vector2 screenPoint, float maxDistance, bool hitAreas = false)
            => Camera is { } camera ? RaycastAll(camera.ProjectRayOrigin(screenPoint), camera.ProjectRayNormal(screenPoint), maxDistance, hitAreas) : new();

        /// <summary>屏幕点对应的世界位置：命中返回碰撞点，未命中返回射线上 distance 处的点</summary>
        public static Vector3 GetPoint(Vector2 screenPoint, float distance)
        {
            if (Camera is not { } camera) return Vector3.Zero;
            var origin = camera.ProjectRayOrigin(screenPoint);
            var direction = camera.ProjectRayNormal(screenPoint);
            return Raycast(origin, direction, distance)?.Point ?? origin + direction * distance;
        }

        private static RayHit? Cast(Vector3 origin, Vector3 direction, float maxDistance, bool hitAreas, Godot.Collections.Array<Rid> exclude, out Rid rid)
        {
            rid = default;
            using var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction.Normalized() * maxDistance, DefaultMask, exclude);
            query.CollideWithAreas = hitAreas;
            var result = World.DirectSpaceState.IntersectRay(query);
            if (result.Count == 0) return null;
            rid = result["rid"].AsRid();
            var point = result["position"].AsVector3();
            return new RayHit(point, result["normal"].AsVector3(), origin.DistanceTo(point), result["collider"].As<Node3D>());
        }
    }

    /// <summary>3D 范围检测。layersAndTags 形如 "Enemy", "tags", "Boss"：先写物理层名，"tags" 之后写分组名。</summary>
    public static class AreaManager
    {
        private const int MaxResults = 256;

        public static List<Node3D> SphereDetect(Vector3 center, float radius, params string[] layersAndTags)
            => Detect(new SphereShape3D { Radius = radius }, new Transform3D(Basis.Identity, center), layersAndTags);

        /// <param name="localCenter">相对 father 的局部坐标，盒子随 father 旋转</param>
        public static List<Node3D> CubeDetect(Node3D father, Vector3 localCenter, Vector3 size, params string[] layersAndTags)
            => Detect(new BoxShape3D { Size = size },
                new Transform3D(father.GlobalBasis.Orthonormalized(), father.ToGlobal(localCenter)), layersAndTags);

        public static List<Node3D> SphereDetect(Action<Node3D> onDetect, Vector3 center, float radius, params string[] layersAndTags)
            => Notify(SphereDetect(center, radius, layersAndTags), onDetect);

        public static List<Node3D> CubeDetect(Action<Node3D> onDetect, Node3D father, Vector3 localCenter, Vector3 size, params string[] layersAndTags)
            => Notify(CubeDetect(father, localCenter, size, layersAndTags), onDetect);

        private static List<Node3D> Notify(List<Node3D> nodes, Action<Node3D> onDetect)
        {
            foreach (var node in nodes) onDetect?.Invoke(node);
            return nodes;
        }

        private static List<Node3D> Detect(Shape3D shape, Transform3D transform, string[] layersAndTags)
        {
            var (mask, tags) = STAssistant.GetLayersAndTags(layersAndTags);
            using var query = new PhysicsShapeQueryParameters3D { Shape = shape, Transform = transform, CollisionMask = mask };
            return HowRoot.Tree.Root.FindWorld3D().DirectSpaceState.IntersectShape(query, MaxResults)
                .Select(hit => hit["collider"].As<Node3D>())
                .Where(node => node != null && (tags.Length == 0 || node.HasAnyTag(tags)))
                .Distinct().ToList();
        }
    }
}
