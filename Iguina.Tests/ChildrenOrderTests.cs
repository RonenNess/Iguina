using Iguina.Entities;

namespace Iguina.Tests
{
    /// <summary>
    /// Tests for changing the children list of an entity while the list is being iterated.
    /// </summary>
    public class ChildrenOrderTests
    {
        const float DeltaTime = 0.016f;

        UISystem _system = null!;
        Entity _first = null!;
        Entity _second = null!;
        Entity _third = null!;

        [SetUp]
        public void Setup()
        {
            _system = new UISystem(new TestRenderer(), new TestInputProvider());
            _first = _system.Root.AddChild(new Entity(_system, null!));
            _second = _system.Root.AddChild(new Entity(_system, null!));
            _third = _system.Root.AddChild(new Entity(_system, null!));
        }

        /// <summary>Runs an action once, from inside the update of the first entity.</summary>
        void RunDuringUpdate(Action action)
        {
            _first.Events.BeforeUpdate = (Entity _) =>
            {
                _first.Events.BeforeUpdate = null!;
                action();
            };
            _system.Update(DeltaTime);
        }

        void AssertChildren(params Entity[] expected)
        {
            var children = new List<Entity>();
            _system.Root.IterateChildren((Entity child) => { children.Add(child); return true; });
            Assert.That(children, Is.EqualTo(expected));
        }

        [Test]
        public void BringToFrontDuringUpdate()
        {
            RunDuringUpdate(() => _first.BringToFront());
            _system.Update(DeltaTime);
            AssertChildren(_second, _third, _first);
        }

        [Test]
        public void PushToBackDuringUpdate()
        {
            RunDuringUpdate(() => _third.PushToBack());
            _system.Update(DeltaTime);
            AssertChildren(_third, _first, _second);
        }

        [Test]
        public void RemoveAfterBringToFrontDuringUpdate()
        {
            RunDuringUpdate(() => _first.BringToFront());
            _system.Update(DeltaTime);
            _first.RemoveSelf();
            _system.Update(DeltaTime);
            AssertChildren(_second, _third);
        }

        [Test]
        public void RemoveBeforeDelayedBringToFrontIsApplied()
        {
            RunDuringUpdate(() => _first.BringToFront());
            _first.RemoveSelf();
            _system.Update(DeltaTime);
            AssertChildren(_second, _third);
        }

        [Test]
        public void RemoveBeforeDelayedAddIsApplied()
        {
            var added = new Entity(_system, null!);
            RunDuringUpdate(() => _system.Root.AddChild(added));
            added.RemoveSelf();
            _system.Update(DeltaTime);
            AssertChildren(_first, _second, _third);
        }

        [Test]
        public void AddBeforeDelayedRemoveIsApplied()
        {
            RunDuringUpdate(() => _first.RemoveSelf());
            _system.Root.AddChild(_first);
            _system.Update(DeltaTime);
            AssertChildren(_second, _third, _first);
        }

        [Test]
        public void RandomChangesNeverDuplicateOrLoseChildren()
        {
            const int Rounds = 2000;
            const int MaxChangesPerRound = 6;
            var random = new Random(1);
            var entities = new[] { _second, _third, new Entity(_system, null!), new Entity(_system, null!) };

            void ChangeRandomly()
            {
                for (int i = random.Next(MaxChangesPerRound); i > 0; i--)
                {
                    var entity = entities[random.Next(entities.Length)];
                    if (entity.Parent == null) { _system.Root.AddChild(entity, (random.Next(2) == 0) ? 0 : null); }
                    else
                    {
                        switch (random.Next(3))
                        {
                            case 0: entity.RemoveSelf(); break;
                            case 1: entity.BringToFront(); break;
                            default: entity.PushToBack(); break;
                        }
                    }
                }
            }

            for (int round = 0; round < Rounds; round++)
            {
                RunDuringUpdate(ChangeRandomly);
                ChangeRandomly();
                _system.Update(DeltaTime);

                var children = new List<Entity>();
                _system.Root.IterateChildren((Entity child) => { children.Add(child); return true; });
                Assert.That(children, Is.EquivalentTo(entities.Where(x => x.Parent != null).Append(_first)));
            }
        }
    }
}
