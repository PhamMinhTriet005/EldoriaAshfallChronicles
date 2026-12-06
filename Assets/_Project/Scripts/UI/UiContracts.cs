using Eldoria.Network;

namespace Eldoria.UI
{
    /// <summary>
    /// Contract implemented by top-level UI screens controlled by the 5-Screen Flow.
    /// </summary>
    public interface IScreenView
    {
        GameScreenId ScreenId { get; }
        void Show();
        void Hide();
    }
}
