using System.Collections;
using ProjectMuseum.Data;
using ProjectMuseum.Guests;
using TMPro;
using UniRx;
using UnityEngine;
using Zenject;

namespace ProjectMuseum
{
    /// <summary>
    /// The museum's money and guest count in the bottom bar — port of Godot's
    /// <c>BottomBarMuseumUi</c> money/guest fields. Only fills in text: the text objects are real
    /// scene objects under the bottom bar's "Money Bar" / "Guest Bar":
    ///
    /// - <c>Money Bar/Money Text</c>: the balance, live from <see cref="MuseumDataModel.Money"/>.
    /// - <c>Money Bar/Money Added Text</c>: "+$x" for a second whenever money comes in (Godot OnMuseumBalanceAdded).
    /// - <c>Guest Bar/Guest Count Text</c>: guests currently inside the museum.
    ///
    /// Assign them below, or leave empty to find them by those names. Create them with
    /// Tools ▸ Project Museum ▸ HUD ▸ Add Money &amp; Guest Text (then save the scene).
    /// Added by MuseumSceneBootstrap if the scene doesn't have one.
    /// </summary>
    public class MuseumInfoHud : MonoBehaviour
    {
        public const string MoneyTextName = "Money Text";
        public const string MoneyAddedTextName = "Money Added Text";
        public const string GuestTextName = "Guest Count Text";

        [SerializeField] private TMP_Text moneyText;
        [SerializeField] private TMP_Text moneyAddedText;
        [SerializeField] private TMP_Text guestText;
        [SerializeField, Min(0.2f)] private float gainFlashSeconds = 1f;

        [InjectOptional] private MuseumDataModel _model;

        private GuestController _guestController;
        private float _lastMoney = float.NaN;
        private Coroutine _flash;
        private readonly CompositeDisposable _subs = new CompositeDisposable();

        private void Start()
        {
            if (moneyText == null) moneyText = FindText(MoneyTextName);
            if (moneyAddedText == null) moneyAddedText = FindText(MoneyAddedTextName);
            if (guestText == null) guestText = FindText(GuestTextName);
            if (moneyText == null)
                Debug.LogWarning("[MuseumInfoHud] No 'Money Text' under the Money Bar — run Tools ▸ Project Museum ▸ HUD ▸ " +
                                 "Add Money & Guest Text and save the scene.", this);
            if (moneyAddedText != null) moneyAddedText.gameObject.SetActive(false);

            if (_model != null)
            {
                _model.EnsureInitialized();
                _model.Money.Subscribe(OnMoneyChanged).AddTo(_subs);
            }

            _guestController = FindFirstObjectByType<GuestController>();
            if (_guestController != null)
            {
                _guestController.GuestEnteredMuseum += OnGuestsChanged;
                _guestController.GuestExitedMuseum += OnGuestsChanged;
            }
            RefreshGuests();
        }

        private void OnDestroy()
        {
            _subs.Dispose();
            if (_guestController != null)
            {
                _guestController.GuestEnteredMuseum -= OnGuestsChanged;
                _guestController.GuestExitedMuseum -= OnGuestsChanged;
            }
        }

        private void OnMoneyChanged(float money)
        {
            if (moneyText != null) moneyText.text = $"${money:N0}";
            if (!float.IsNaN(_lastMoney) && money > _lastMoney && moneyAddedText != null)
            {
                moneyAddedText.text = $"+${money - _lastMoney:0.#}";
                if (_flash != null) StopCoroutine(_flash);
                _flash = StartCoroutine(Flash());
            }
            _lastMoney = money;
        }

        private IEnumerator Flash()
        {
            moneyAddedText.gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(gainFlashSeconds);
            moneyAddedText.gameObject.SetActive(false);
            _flash = null;
        }

        private void OnGuestsChanged(GuestAgent guest) => RefreshGuests();

        private void RefreshGuests()
        {
            if (guestText != null) guestText.text = (_guestController != null ? _guestController.GuestsInMuseum : 0).ToString();
        }

        private static TMP_Text FindText(string name)
        {
            foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == name) return t;
            return null;
        }
    }
}
