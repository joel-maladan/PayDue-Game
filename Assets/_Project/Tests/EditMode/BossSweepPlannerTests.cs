using NUnit.Framework;
using UnityEngine;

namespace PayDue.Tests
{
    /// <summary>
    /// Laser menyapu selalu menyisakan jalan kabur (revisi 18 Des, Tahap 6).
    /// Arena 36x22 berpusat di (0,0); mulut boss di (0,4) seperti di scene.
    /// Arah +1 = berlawanan jarum jam, -1 = searah jarum jam.
    /// </summary>
    public class BossSweepPlannerTests
    {
        private static readonly Rect Arena = new Rect(-18f, -11f, 36f, 22f);
        private static readonly Vector2 Mouth = new Vector2(0f, 4f);
        private const float Sweep = 90f;

        [Test]
        public void PlayerNearTopWall_SweepMovesDownAwayFromTopWall()
        {
            // Pemain kiri-atas, 1 unit di bawah langit-langit. Sapuan searah jarum jam akan
            // mendorongnya ke langit-langit; berlawanan jarum jam menggiringnya ke kiri-bawah.
            SweepPlan plan = BossSweepPlanner.Plan(Mouth, new Vector2(-10f, 10f), Arena, Sweep);

            Assert.AreEqual(1, plan.Direction);
        }

        [Test]
        public void PlayerNearBottomWall_SweepMovesUpAwayFromBottomWall()
        {
            // Pemain kiri-bawah, 1 unit di atas dasar. Berlawanan jarum jam menyapu ke kanan-bawah
            // (menjepit ke dasar); searah jarum jam menggiringnya ke kiri-atas.
            SweepPlan plan = BossSweepPlanner.Plan(Mouth, new Vector2(-10f, -10f), Arena, Sweep);

            Assert.AreEqual(-1, plan.Direction);
        }

        [Test]
        public void PlayerInMiddle_PlanIsDeterministicAndSweepPassesThroughPlayer()
        {
            // Tepat di bawah mulut: ruang kiri dan kanan sama (18 unit), seri -> berlawanan jarum jam.
            Vector2 player = new Vector2(0f, -2f);
            SweepPlan first = BossSweepPlanner.Plan(Mouth, player, Arena, Sweep);
            SweepPlan second = BossSweepPlanner.Plan(Mouth, player, Arena, Sweep);

            Assert.AreEqual(1, first.Direction);
            Assert.AreEqual(first.StartAngle, second.StartAngle);
            Assert.AreEqual(first.Direction, second.Direction);
            // Sinar lurus ke bawah (-90 derajat) tepat di tengah sapuan, mulai dari -135.
            Assert.AreEqual(-135f, first.StartAngle, 0.01f);
            Assert.AreEqual(-90f, first.AngleAt(0.5f, Sweep), 0.01f);
        }
    }
}
