using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace TJBakeBench
{
    /// <summary>A unit's place in the grid and its phase on the little circle it walks.</summary>
    public struct BenchHome : IComponentData
    {
        public float3 Position;
        public float Phase;
    }

    /// <summary>Singleton: whether units walk. Absent or false leaves them standing on their home.</summary>
    public struct BenchMove : IComponentData
    {
        public bool Enabled;
    }

    /// <summary>Walks every unit round a half-metre circle about its home, facing the way it goes, so transforms change every frame.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    [BurstCompile]
    public partial struct BenchMoveSystem : ISystem
    {
        private const float Radius = 0.5f;
        private const float Speed = 0.8f; // radians a second

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool move = SystemAPI.TryGetSingleton(out BenchMove m) && m.Enabled;
            new MoveJob { Time = (float)SystemAPI.Time.ElapsedTime, Move = move }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct MoveJob : IJobEntity
        {
            public float Time;
            public bool Move;

            private void Execute(in BenchHome home, ref LocalTransform transform)
            {
                if (!Move)
                {
                    transform.Position = home.Position;
                    transform.Rotation = quaternion.identity;
                    return;
                }
                float a = home.Phase + Time * Speed;
                math.sincos(a, out float s, out float c);
                transform.Position = home.Position + new float3(c, 0f, s) * Radius;
                // Tangent of the circle, counter-clockwise seen from above.
                transform.Rotation = quaternion.LookRotationSafe(new float3(-s, 0f, c), math.up());
            }
        }
    }
}
