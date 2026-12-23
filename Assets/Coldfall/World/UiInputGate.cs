namespace Coldfall.World
{
    /// <summary>
    /// Shared lightweight gate between presentation menus (Main Menu, Pause, Inventory, Clothing,
    /// Map, Bite Modal, Death Screen) and player input/camera scripts without introducing a
    /// circular assembly reference from <c>Coldfall.Player</c> to <c>Coldfall.Presentation</c>.
    /// </summary>
    public static class UiInputGate
    {
        /// <summary>True whenever a clickable overlay owns the cursor and suppresses gameplay input.</summary>
        public static bool GameplayBlocked { get; set; }

        /// <summary>True while the title / main menu is visible (also keeps simulation paused).</summary>
        public static bool OnMainMenu { get; set; }
    }
}
