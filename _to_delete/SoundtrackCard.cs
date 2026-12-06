using UnityEngine;

namespace FocusBubble
{
    /// <summary>Anything a pointer can pick soundtracks from (the carousel or the side menu).</summary>
    public interface ISoundtrackPicker
    {
        bool AcceptsInput { get; }
        void Click(int index);
        void SetHover(int index);
    }

    /// <summary>Marks a card or menu tile so a pointer ray can tell which option it hit.</summary>
    public class SoundtrackCard : MonoBehaviour
    {
        public int index;
        public ISoundtrackPicker picker;
    }
}
