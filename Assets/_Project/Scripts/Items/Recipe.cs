using System;
using System.Collections.Generic;

namespace Sweep.Items
{
    [Serializable]
    public sealed class Ingredient
    {
        public ItemDefinition Item;
        public int Amount = 1;
    }

    [Serializable]
    public sealed class Recipe
    {
        public string Key;
        public string Category = "Grondstoffen";
        public ItemDefinition Result;
        public int Amount = 1;
        public float CraftTime = 3f;
        public ItemDefinition Tool;
        public List<Ingredient> Ingredients = new List<Ingredient>();
    }
}
