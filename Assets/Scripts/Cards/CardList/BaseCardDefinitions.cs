using System.Collections.Generic;
using Cards.Actions;
using Util;
using Types;

namespace Cards.CardList
{
    // Cards are grouped by rarity, and by category inside each rarity.
    // The registry reads them in this order, so anything that lists every card shows them this way too.



    // ===== Developer =====
    [CardDefinition("DeveloperAttack")]
    [StartingDeck(StartingDecks.developer, 2)]
    public sealed class DeveloperAttackDefinition : CardDefinition
    {
        public override string DisplayName => "Developer Attack";
        public override Rarity Rarity => Rarity.Developer;
        public override CardSet CardSet => CardSet.Developer;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.EveryEnemy);
        public override bool CanShowInShop => false;
        public override List<AbstractAction> BuildActions() => Actions(new AttackAllAction(0, "basic", null, 1000));
    }

    [CardDefinition("DeveloperPush")]
    [StartingDeck(StartingDecks.developer, 2)]
    public sealed class DeveloperPushDefinition : CardDefinition
    {
        public override string DisplayName => "Developer Push";
        public override Rarity Rarity => Rarity.Developer;
        public override CardSet CardSet => CardSet.Developer;
        public override TargetDefinition TargetDefinition => TargetDefinition.None;
        public override bool CanShowInShop => false;
        public override List<AbstractAction> BuildActions() => Actions(new PushAllEnemiesAwayAction(0, "basic", null, 1000));
    }

    [CardDefinition("DeveloperShield")]
    [StartingDeck(StartingDecks.developer, 2)]
    public sealed class DeveloperShieldDefinition : CardDefinition
    {
        public override string DisplayName => "Developer Shield";
        public override Rarity Rarity => Rarity.Developer;
        public override CardSet CardSet => CardSet.Developer;
        public override TargetDefinition TargetDefinition => TargetDefinition.None;
        public override bool CanShowInShop => false;
        public override List<AbstractAction> BuildActions() => Actions(new ShieldAction(0, "basic", null, 1000));
    }





    // ===== Common =====

    // -- Direct Offense --
    [CardDefinition("Attack")]
    [StartingDeck(StartingDecks.basic, 4)]
    public sealed class Attack : CardDefinition
    {
        public override string DisplayName => "Attack";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => false;
        public override List<AbstractAction> BuildActions() =>
            Actions(new AttackAction(1, "basic", null, 6, "EnergyExplosionYellow"));
    }
    [CardDefinition("Bot")]
    public sealed class Bot : CardDefinition
    {
        public override string DisplayName => "Bot Swarm";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(1, "basic", null, 3),
            new AttackAction(0, "basic", null, 3),
            new AttackAction(0, "basic", null, 3)
        );
    }
    
    [CardDefinition("Bruteforce")]
    public sealed class Bruteforce : CardDefinition
    {
        public override string DisplayName => "Brute Force";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(2, "basic", null, 15),
            new PushEnemyAwayAction(0,  "basic", null, 1)
        );
    }

    // -- Direct Defense --
    [CardDefinition("Block")]
    [StartingDeck(StartingDecks.basic, 4)]
    public sealed class Block : CardDefinition
    {
        public override string DisplayName => "Block";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => false;
        public override List<AbstractAction> BuildActions() => Actions(
            new ShieldAction(1, "basic", null, 6)
        );
    }

    // -- Mark --
    [CardDefinition("Mark")]
    public sealed class MarkCard : CardDefinition
    {
        public override string DisplayName => "Mark";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new ApplyStatusToEntityAction(0, "basic", null, StatusApplicationType.Mark, 1),
            new ScrapCurrentCardAction(0, "basic", null)
        );
    }
    [CardDefinition("Lockdown")]
    public sealed class Lockdown : CardDefinition
    {
        public override string DisplayName => "Lockdown";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new ShieldAction(2, "basic", null, 10),
            new ApplyStatusToEntityAction(0, "basic", null, StatusApplicationType.Mark, 1)
        );
    }
    [CardDefinition("Tunnel")]
    public sealed class Tunnel : CardDefinition
    {
        public override string DisplayName => "Tunnel";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new ApplyStatusToEntityAction(1, "basic", null, StatusApplicationType.Mark, 1),
            new DrawCardAction(0, "basic", null, 1)
        );
    }

    // -- Turret --
    // Builds the enemies database's "Turret" entry, whose side must be Ally.
    [CardDefinition("Deploy")]
    public sealed class Deploy : CardDefinition
    {
        public override string DisplayName => "Deploy";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.EmptyTile, 2);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new SpawnTurretAction(2, "basic", null)
        );
    }
    // Every turret fires now, as an extra shot on top of its own turn.
    [CardDefinition("Volley")]
    public sealed class Volley : CardDefinition
    {
        public override string DisplayName => "Volley";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(1, "basic", null, 10),
            new TriggerTurretsAction(1, "basic", null)
        );
    }

    // Buffs one turret next to the player: every shot it fires deals 3 more damage, for the rest of the combat.
    [CardDefinition("Arm")]
    public sealed class Arm : CardDefinition
    {
        public override string DisplayName => "Arm";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition =>
            new TargetDefinition(TargetType.AnyEntity, 1, SpawnTurretAction.DefaultTurretName);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new ArmTurretAction(1, "basic", null, 3)
        );
    }

    // Heals every turret on the board to full.
    [CardDefinition("Repair")]
    public sealed class Repair : CardDefinition
    {
        public override string DisplayName => "Repair";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.EveryEnemy);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new RepairTurretsAction(1, "basic", null),
            new DrawCardAction(0, "basic", null, 1)
        );
    }

    // -- Crystal --
    // Places the enemies database's "Crystal" entry, whose side must be Neutral (it never takes a turn).
    [CardDefinition("Crystallize")]
    public sealed class Crystallize : CardDefinition
    {
        public override string DisplayName => "Crystallize";
        public override Rarity Rarity => Rarity.Common;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.EmptyTile, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new SpawnCrystalAction(2, "basic", null)
        );
    }





    // ===== Uncommon =====

    // -- Direct Offense --
    [CardDefinition("Finishing Blow")]
    public sealed class FinishingBlow : CardDefinition
    {
        public override string DisplayName => "Force Quit";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(1, "basic", null, 18),
            new ScrapCurrentCardAction(0, "basic", null));
    }

    // -- Conditional offense --
    [CardDefinition("Surrounded")]
    public sealed class Surrounded : CardDefinition
    {
        public override string DisplayName => "Overload";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(1, "basic", null, 4),
            new AttackIfSurroundedAction(0, "basic", null, 6)
        );
    }

    // -- Area Offense --

    // -- Player Displacement --
    // Cool but doesnt fit really
    // [CardDefinition("Force")]
    // public sealed class Force : CardDefinition
    // {
    //     public override string DisplayName => "Backspace";
    //     public override Rarity Rarity => Rarity.Uncommon;
    //     public override CardSet CardSet => CardSet.Base;
    //     public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
    //     public override bool CanShowInShop => true;
    //     public override List<AbstractAction> BuildActions() => Actions(
    //         new AttackAction(4, "basic", null, 8),
    //         new PushPlayerAwayFromTargetAction(0, "basic", null, 1)
    //     );
    // }

    // -- Conditional Defense --

    // -- Draw and Filtering --
    [CardDefinition("Quick Draw")]
    public sealed class QuickDraw : CardDefinition
    {
        public override string DisplayName => "Download";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new RaiseCostAction(0, "basic", null),
            new DrawCardAction(0, "basic", null, 3)
        );
    }

    [CardDefinition("Opening Act")]
    public sealed class OpeningAct : CardDefinition
    {
        public override string DisplayName => "Opening Act";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(0, "basic", null, 2),
            new FirstCardEnergyCardAction(0,  "basic", null, 1),
            new ScrapCurrentCardAction(0, "basic", null)
        );
    }

    // -- Mark --
    [CardDefinition("Spear Phishing")]
    public sealed class SpearPhishing : CardDefinition
    {
        public override string DisplayName => "Spear Phishing";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackIfMarkedAction(1, "basic", null, 15)
        );
    }

    [CardDefinition("Track")]
    public sealed class Track : CardDefinition
    {
        public override string DisplayName => "Track";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.AnyEnemy, 1);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(1, "basic", null, 4),
            new ApplyStatusToEntityAction(0, "basic", null, StatusApplicationType.Mark, 1)
        );
    }

    [CardDefinition("Incognito")]
    public sealed class Incognito : CardDefinition
    {
        public override string DisplayName => "Incognito";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new GainEnergyPerMarkedEnemyAction(0, "basic", null),
            new ConsumeAllMarksAction(0, "basic", null)
        );
    }

    // -- Turret --
    // Every turret on the board gains 10 max health (and 10 health) for the rest of the combat.
    [CardDefinition("Reinforce")]
    public sealed class Reinforce : CardDefinition
    {
        public override string DisplayName => "Reinforce";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new ReinforceTurretsAction(1, "basic", null, 10),
            new ScrapCurrentCardAction(0, "basic", null)
        );
    }
    


    // -- Powers --
    // A power lasts the rest of the combat and shows on the power shelf (see PowerStatus).
    [CardDefinition("Static Field")]
    public sealed class StaticField : CardDefinition
    {
        public override string DisplayName => "Static Field";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new GainPowerAction(1, "basic", null, () => new Types.Statuses.StaticFieldPower(3))
        );
    }

    [CardDefinition("Vigilance")]
    public sealed class Vigilance : CardDefinition
    {
        public override string DisplayName => "Vigilance";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new GainPowerAction(1, "basic", null, () => new Types.Statuses.VigilancePower())
        );
    }

    [CardDefinition("Resonance")]
    public sealed class Resonance : CardDefinition
    {
        public override string DisplayName => "Resonance";
        public override Rarity Rarity => Rarity.Uncommon;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.Self);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new GainPowerAction(1, "basic", null, () => new Types.Statuses.ResonancePower())
        );
    }





    // ===== Rare =====

    // -- Player Displacement --
    // Cool card but not helpful right now
    // [CardDefinition("Warp")]
    // public sealed class Warp : CardDefinition
    // {
    //     public override string DisplayName => "Hot Swap";
    //     public override Rarity Rarity => Rarity.Rare;
    //     public override CardSet CardSet => CardSet.Base;
    //     public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.RandomEnemy);
    //     public override bool CanShowInShop => true;
    //     public override List<AbstractAction> BuildActions() => Actions(
    //         new SwapWithEntityAction(0, "basic", null),
    //         new ScrapCurrentCardAction(0, "basic", null)
    //     );
    // }

    // -- Mark --
    [CardDefinition("Email Chain")]
    public sealed class EmailChain : CardDefinition
    {
        public override string DisplayName => "Email Chain";
        public override Rarity Rarity => Rarity.Rare;
        public override CardSet CardSet => CardSet.Base;
        public override TargetDefinition TargetDefinition => new TargetDefinition(TargetType.EveryEnemy, 3);
        public override bool CanShowInShop => true;
        public override List<AbstractAction> BuildActions() => Actions(
            new AttackAction(4, "basic", null, 1),
            new ApplyStatusToEntityAction(0, "basic", null, StatusApplicationType.Mark, 1)
        );
    }
}
