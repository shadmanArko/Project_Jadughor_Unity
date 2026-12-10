using ProjectMuseum.Data;
using ProjectMuseum.Guests;
using ProjectMuseum.Narrative;
using UnityEngine;
using Zenject;

namespace ProjectMuseum.Economy
{
    /// <summary>
    /// Ticket sales. Port of Godot's <c>TicketCounter</c>: every guest who walks in through the
    /// door buys a ticket. Godot only tallied the revenue (the server credited it); here the price
    /// is added to the museum balance straight away. Price = <see cref="MuseumInfo.TicketPrice"/>
    /// (12.5 from the starting data, saved with the museum).
    ///
    /// The day's tally (<see cref="TicketsSoldToday"/>, <see cref="RevenueToday"/>) resets when the
    /// day ends — ready for a day-end report. Put one in Museum.unity under the SceneContext.
    /// </summary>
    public class TicketCounter : MonoBehaviour
    {
        [Tooltip("Auto-found when empty.")]
        [SerializeField] private GuestController guests;

        [InjectOptional] private MuseumDataModel _model;

        public int TicketsSoldToday { get; private set; }
        public float RevenueToday { get; private set; }

        private void Start()
        {
            if (guests == null) guests = FindFirstObjectByType<GuestController>();
            if (guests == null)
            {
                Debug.LogWarning("[TicketCounter] No GuestController in the scene — no ticket income.", this);
                return;
            }
            if (_model == null) Debug.LogWarning("[TicketCounter] No MuseumDataModel — keep this under the SceneContext.", this);

            guests.GuestEnteredMuseum += OnGuestEntered;
        }

        private void OnEnable() => MuseumActions.DayEnded += ResetDay;

        private void OnDisable() => MuseumActions.DayEnded -= ResetDay;

        private void OnDestroy()
        {
            if (guests != null) guests.GuestEnteredMuseum -= OnGuestEntered;
        }

        private void OnGuestEntered(GuestAgent guest)
        {
            if (_model == null) return;
            var price = _model.Info.TicketPrice;
            TicketsSoldToday++;
            RevenueToday += price;
            _model.AddMoney(price);
        }

        private void ResetDay()
        {
            TicketsSoldToday = 0;
            RevenueToday = 0f;
        }
    }
}
