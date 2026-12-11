using Cards;
using Entities;

namespace WorldEvents
{
    public class SwapEnemiesWorldEvent : SwapEntitiesWorldEvent
    {
        public SwapEnemiesWorldEvent(AbstractEntity firstEnemy, AbstractEntity secondEnemy)
            : base(firstEnemy, secondEnemy)
        {
        }

        protected override bool CanSwap(AbstractEntity firstEntity, AbstractEntity secondEntity)
        {
            return base.CanSwap(firstEntity, secondEntity) &&
                   firstEntity.entityType == EntityType.Enemy &&
                   secondEntity.entityType == EntityType.Enemy;
        }
    }
}
