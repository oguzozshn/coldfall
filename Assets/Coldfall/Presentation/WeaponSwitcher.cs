using Coldfall.Player;
using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Coldfall.Presentation
{
    /// <summary>
    /// 4-slot quick weapon switcher (<c>1–4</c> keys) swapping between the real 3D Crowbar,
    /// Hatchet, Kitchen Knife, and Shotgun models under the camera rig.
    /// </summary>
    public sealed class WeaponSwitcher : MonoBehaviour
    {
        [SerializeField] private Transform[] slotModels = new Transform[4];
        [SerializeField] private MeleeSwing melee;
        [SerializeField] private PlayerCombatAndInteraction combat;

        private int _activeSlot;
        private AudioSource _audio;
        private AudioClip _swapClip;

        public int ActiveSlot => _activeSlot;
        public bool IsShotgunEquipped => _activeSlot == 3;
        public int ShotgunShells => combat != null ? combat.ShotgunShellsRemaining : 0;

        public bool OwnsSlot(int index)
        {
            var session = ColdfallGameSession.Current;
            if (session == null || session.Inventory == null)
            {
                return index == 0;
            }

            return index switch
            {
                0 => session.Inventory.CountById("crowbar") > 0 || true, // starter fallback
                1 => session.Inventory.CountById("hatchet") > 0 || session.Inventory.CountById("fire_axe") > 0,
                2 => session.Inventory.CountById("kitchen_knife") > 0,
                3 => session.Inventory.CountById("pump_shotgun") > 0,
                _ => false,
            };
        }

        public void Configure(Transform[] models, MeleeSwing meleeSwing, PlayerCombatAndInteraction combatComp)
        {
            slotModels = models ?? new Transform[4];
            melee = meleeSwing;
            combat = combatComp;
            BindAmmo();
            ApplySlot(0, playSound: false);
        }

        private void BindAmmo()
        {
            if (combat == null)
            {
                return;
            }

            combat.BindInventoryAmmo(
                () => ColdfallGameSession.Current != null && ColdfallGameSession.Current.Inventory != null
                    ? ColdfallGameSession.Current.Inventory.CountById("shotgun_shells")
                    : 0,
                () => ColdfallGameSession.Current != null && ColdfallGameSession.Current.Inventory != null
                    && ColdfallGameSession.Current.Inventory.ConsumeById("shotgun_shells", 1));
        }

        private void Awake()
        {
            melee ??= GetComponent<MeleeSwing>();
            combat ??= GetComponent<PlayerCombatAndInteraction>();
            BindAmmo();
            _audio = GetComponent<AudioSource>();
            _swapClip = BuildSwapClip();
            ApplySlot(_activeSlot, playSound: false);
        }

        private void Update()
        {
            if (UiInputGate.GameplayBlocked)
            {
                return;
            }

            var kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.digit1Key.wasPressedThisFrame) SelectSlot(0);
            else if (kb.digit2Key.wasPressedThisFrame) SelectSlot(1);
            else if (kb.digit3Key.wasPressedThisFrame) SelectSlot(2);
            else if (kb.digit4Key.wasPressedThisFrame) SelectSlot(3);

            // When Shotgun is equipped in slot 4, Left-Click fires it directly (no hidden F key needed!).
            if (IsShotgunEquipped && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && combat != null)
            {
                combat.TryFireShotgunFromClick();
            }
        }

        public void SelectSlot(int index)
        {
            index = Mathf.Clamp(index, 0, 3);
            if (index == _activeSlot)
            {
                return;
            }

            if (!OwnsSlot(index))
            {
                ColdfallGameSession.Current?.ShowToast(
                    ColdfallLocale.T($"{ColdfallLocale.WeaponName(index)} sende yok!", $"You don't have {ColdfallLocale.WeaponName(index)}!"));
                return;
            }

            ApplySlot(index, playSound: true);
        }

        private void ApplySlot(int index, bool playSound)
        {
            _activeSlot = index;
            Transform activeTransform = null;

            if (slotModels != null)
            {
                for (var i = 0; i < slotModels.Length; i++)
                {
                    if (slotModels[i] == null)
                    {
                        continue;
                    }

                    var on = i == index;
                    slotModels[i].gameObject.SetActive(on);
                    if (on)
                    {
                        activeTransform = slotModels[i];
                    }
                }
            }

            if (melee != null)
            {
                melee.SuppressSwing = index == 3;
                if (activeTransform != null)
                {
                    if (index == 3)
                    {
                        // Levelled forward-aiming FPS shotgun pose (Quaternius Shotgun_1 barrel points along -Z after FitLongestAxisToZ).
                        activeTransform.localPosition = new Vector3(0.22f, -0.20f, 0.42f);
                        activeTransform.localRotation = Quaternion.Euler(1.5f, 176.5f, 0f);
                    }
                    else if (index == 1)
                    {
                        // Hatchet: heavier, longer reach, slower overhead chop.
                        melee.ConfigureWeaponProfile(
                            activeTransform, 1.35f, 0.66f, 1.05f, 1.22f, 1.30f,
                            new Vector3(0.30f, -0.28f, 0.42f), new Vector3(14f, -18f, 8f),
                            new Vector3(0.40f, 0.06f, 0.22f), new Vector3(-42f, 22f, 18f));
                    }
                    else if (index == 2)
                    {
                        // Kitchen Knife: nimble close-range fast slash.
                        melee.ConfigureWeaponProfile(
                            activeTransform, 0.78f, 0.40f, 0.42f, 0.68f, 0.62f,
                            new Vector3(0.24f, -0.22f, 0.34f), new Vector3(6f, -24f, -4f),
                            new Vector3(0.36f, -0.14f, 0.22f), new Vector3(-16f, 32f, 12f));
                    }
                    else
                    {
                        // Crowbar: balanced mid-range pry & swing.
                        melee.ConfigureWeaponProfile(
                            activeTransform, 1.00f, 0.56f, 0.78f, 1.00f, 1.00f,
                            new Vector3(0.28f, -0.26f, 0.42f), new Vector3(12f, -16f, 6f),
                            new Vector3(0.42f, -0.12f, 0.20f), new Vector3(-28f, 38f, 24f));
                    }
                }
            }

            if (playSound && _audio != null && _swapClip != null)
            {
                _audio.PlayOneShot(_swapClip, 0.45f);
            }
        }

        private static AudioClip BuildSwapClip()
        {
            const int sr = 22050;
            const int count = 2205;
            var data = new float[count];
            var rng = new System.Random(7731);
            for (var i = 0; i < count; i++)
            {
                var u = i / (float)count;
                var env = Mathf.Sin(u * Mathf.PI) * (1f - u);
                data[i] = ((float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f + Mathf.Sin(u * 90f) * 0.25f) * env;
            }

            var clip = AudioClip.Create("WeaponSwap", count, 1, sr, stream: false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
