namespace ActionPlatformer.Flow
{
    // 2026-12-08 team spec 게임규칙/난이도: chosen when a new game starts; it sets the player's hearts.
    // Normal is 0 so a record saved before difficulty existed, or a stage played straight from the editor, is 보통.
    public enum Difficulty { Normal = 0, Easy = 1, Hard = 2 }

    public static class DifficultyRules
    {
        public static int Hearts(Difficulty difficulty)
        {
            switch (difficulty)
            {
                case Difficulty.Easy: return 5;
                case Difficulty.Hard: return 1;
                default: return 3;
            }
        }

        public static string Label(Difficulty difficulty)
        {
            switch (difficulty)
            {
                case Difficulty.Easy: return "쉬움";
                case Difficulty.Hard: return "어려움";
                default: return "보통";
            }
        }
    }
}
