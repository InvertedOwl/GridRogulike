using System;
using System.Collections.Generic;
using Cards;
using WorldEvents;

namespace Types.Tiles
{
    public class PairedTilesEntry
    {
        public TileSetEnum TileSet;
        public int PairCount;
        public Dictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>> triggerEvents;
        public Func<List<AbstractWorldEvent>, Card, TileContext, List<AbstractWorldEvent>> cardModifier;
        public Func<List<AbstractWorldEvent>, TileContext, List<AbstractWorldEvent>> incomingEventModifier;
        public string description;
        
        public PairedTilesEntry(TileSetEnum tileSet, int pairCount,  
            Dictionary<TriggerEventTime, Func<TileContext, List<AbstractWorldEvent>>> triggerEvents, 
            Func<List<AbstractWorldEvent>, Card, TileContext, List<AbstractWorldEvent>> cardModifier,
            Func<List<AbstractWorldEvent>, TileContext, List<AbstractWorldEvent>> incomingEventModifier,
            string description)
        {
            TileSet = tileSet;
            PairCount = pairCount;
            this.triggerEvents = triggerEvents;
            this.cardModifier = cardModifier;
            this.incomingEventModifier = incomingEventModifier;
            this.description = description;
        }
        
    }
}