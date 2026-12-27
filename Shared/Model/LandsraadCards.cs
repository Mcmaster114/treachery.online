/*
 * Copyright (C) 2020-2025 Ronald Ossendrijver (admin@treachery.online)
 * This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. This
 * program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details. You should have
 * received a copy of the GNU General Public License along with this program. If not, see <http://www.gnu.org/licenses/>.
 */


namespace Treachery.Shared.Model;

/// <summary>What the cards of the Landsraad do, in the words of the player's skin.</summary>
public static class LandsraadCards
{
    public static Message InfluenceOfLandsraad(Faction influence) => influence switch
    {
        Faction.Green => Message.Express("Look at the next card on auction before you bid."),
        Faction.Blue => Message.Express("In one battle, forbid your opponent to use poison or projectile defenses. Choose before battle plans are made."),
        Faction.Brown => Message.Express("Collect ", Payment.Of(2), " during ", MainPhase.Charity, "."),
        Faction.Pink => Message.Express("Name a stronghold where only you have forces. The next faction to enter it this turn, except your ally, must first pay you ", Payment.Of(Game.EntranceToll), "."),
        Faction.Red => Message.Express("After you win a card, get back ", Payment.Of(3), " of its price (you always pay at least 1)."),
        Faction.Yellow => Message.Express("One of your moves this turn goes 1 territory further."),
        Faction.Orange => Message.Express("Your shipment this turn costs half, rounded up."),
        Faction.Black => Message.Express("During ", MainPhase.Resurrection, ", draw a traitor and then shuffle one of your traitors back."),
        Faction.Grey => Message.Express("After you win a card, discard it and draw the top card of the deck instead."),
        Faction.Cyan => Message.Express("After you lose a battle, keep one of the cards you would discard."),
        Faction.White => Message.Express("Ship up to 3 forces to one territory for the price of 1."),
        Faction.Purple => Message.Express("Revive one leader for free, even if others are alive, or ", InfluencePlayed.MaximumForcesRevived, " extra forces for free."),
        _ => Message.Express("-")
    };

    public static Message InfluenceOfRival(Faction influence) => influence switch
    {
        Faction.Green => Message.Express("In one battle, see a second part of your opponent's battle plan."),
        Faction.Blue => Message.Express("During ", MainPhase.Collection, ", place up to ", InfluencePlayed.MaximumForcesOfBlue, " forces from reserves in the Polar Sink for free."),
        Faction.Brown => Message.Express("During ", MainPhase.Collection, ", discard a treachery card and draw a new one."),
        Faction.Pink => Message.Express("Your next ambassador that is triggered this turn stays on the board."),
        Faction.Red => Message.Express("In one battle, up to 3 of your ordinary forces fight as ", FactionSpecialForce.Red, "."),
        Faction.Yellow => Message.Express("With your next shipment you may bring forces to any territory within 2 territories of the Polar Sink."),
        Faction.Orange => Message.Express("Make an extra shipment of up to ", InfluencePlayed.MaximumForcesOfOrange, " forces from reserves, at half price."),
        Faction.Black => Message.Express("After you win a battle, draw a treachery card if you have room for it."),
        Faction.Grey => Message.Express("During ", MainPhase.ShipmentAndMove, ", move your stronghold 1 territory if you have forces in it."),
        Faction.Cyan => Message.Express("During ", MainPhase.Contemplate, ", place or move one extra terror token."),
        Faction.White => Message.Express("Cards of ", Faction.White, " that are discarded this turn return to your cache."),
        Faction.Purple => Message.Express("If you reveal a face dancer this turn, replace it with a card from the traitor deck at once."),
        _ => Message.Express("-")
    };

    /// <summary>What the Great House of this leader gives as long as they are Speaker.</summary>
    public static (string Name, Message Description) HouseAdvantage(int leaderId) => leaderId switch
    {
        LeaderManager.ThorvaldId => ("Defiance", Message.Express("In battle, add 1 to your total if your opponent's side controls more strongholds than yours.")),
        LeaderManager.ColusId => ("Rule of Law", Message.Express("Your Speaker can't be a traitor or face dancer and can't be captured.")),
        LeaderManager.VoxId => ("Voting Bloc", Message.Express("You also cast a vote for the Fief Ruler.")),
        LeaderManager.HagalId => ("Quartz Fortune", Message.Express("Collect ", Payment.Of(2), " every ", MainPhase.Collection, ".")),
        LeaderManager.MolayId => ("Quiet Fees", Message.Express("Collect ", Payment.Of(1), " whenever a rival uses an Influence card.")),
        _ => ("", Message.Express())
    };

    /// <summary>What the Great House of this leader can do once per game, while they are Speaker.</summary>
    public static (string Name, Message Description) HouseEffect(int leaderId) => leaderId switch
    {
        LeaderManager.ThorvaldId => ("Call to Arms", Message.Express("As your shipment, send up to ", Game.CallToArmsMaximum, " forces from reserves to one territory for free.")),
        LeaderManager.ColusId => ("Ban", Message.Express("At the start of ", MainPhase.ShipmentAndMove, ", name a faction. They can't enter strongholds you occupy this turn.")),
        LeaderManager.VoxId => ("Overrule", Message.Express("After a vote, give the title of Fief Ruler to the other nominee.")),
        LeaderManager.HagalId => ("Cash In", Message.Express("Collect ", Payment.Of(5), ".")),
        LeaderManager.MolayId => ("Call It In", Message.Express("When a rival uses an Influence card, cancel it. The card counts as unused.")),
        _ => ("", Message.Express())
    };
}
