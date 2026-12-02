using MemoriStudios.TJBake.Entities;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace MemoriStudios.TJBake.Tests
{
    public class TJBakeEntityPlaybackTests
    {
        [Test]
        public void PlaybackSystem_PlaysTheRequestedSlotAndHandsBackToIdle()
        {
            using var world = new World("TJBake playback test");
            SystemHandle playback = world.GetOrCreateSystem<TJBakePlaybackSystem>();
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity();
            em.AddComponentData(e, TJBakeControl.Default);
            em.AddComponentData(e, new TJBakeRestart());
            em.AddComponentData(e, TJBakeAnimState.Default);
            DynamicBuffer<TJBakeSlotElement> slots = em.AddBuffer<TJBakeSlotElement>(e);
            slots.Add(new TJBakeSlotElement { Clip = new TJBakeClip { Start = 0, Count = 10, Fps = 10, Loop = true } });
            slots.Add(new TJBakeSlotElement { Clip = new TJBakeClip { Start = 10, Count = 11, Fps = 10, ReturnToIdle = true, ReturnAt = 0.5f } });

            Tick(world, playback, 0.1f);
            Assert.That(em.GetComponentData<TJBakeAnimState>(e).Playback.CurrentSlot, Is.EqualTo(0));

            TJBakeControl control = em.GetComponentData<TJBakeControl>(e);
            control.Slot = 1;
            em.SetComponentData(e, control);
            Tick(world, playback, 0.1f);
            Assert.That(em.GetComponentData<TJBakeAnimState>(e).Playback.CurrentFrame, Is.EqualTo(11f).Within(1e-4f));

            for (int i = 0; i < 4; i++) Tick(world, playback, 0.1f);
            TJBakePlaybackState state = em.GetComponentData<TJBakeAnimState>(e).Playback;
            Assert.That(state.CurrentSlot, Is.EqualTo(0), "the one-shot hands back at returnAt");
            Assert.That(state.Previous.w, Is.GreaterThan(0f), "and blends out of it");
            Assert.That(em.GetComponentData<TJBakeControl>(e).Slot, Is.EqualTo(0), "the control reads back the idle");
        }

        private static void Tick(World world, SystemHandle system, float dt)
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + dt, dt));
            system.Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
