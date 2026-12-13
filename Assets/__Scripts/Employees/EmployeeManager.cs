using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Store;

namespace Supermarket.Employees
{
    /// <summary>
    /// Hire/fire state, dynamic caps, daily wages and the zero-staffing rules
    /// that close sections or stop deliveries/restocking.
    /// </summary>
    public class EmployeeManager : MonoBehaviour
    {
        public EmployeeConfig config;
        public SectionManager sections;
        public NotificationCenter notices;

        readonly Dictionary<EmployeeRole, int> _counts = new Dictionary<EmployeeRole, int>();
        readonly Dictionary<string, bool> _warned = new Dictionary<string, bool>();

        bool _sectionsSubscribed;

        public event Action CountsChanged;
        public event Action<EmployeeRole> EmployeeHired;

        static readonly EmployeeRole[] Roles =
        {
            EmployeeRole.Checkout, EmployeeRole.Butcher, EmployeeRole.Bakery,
            EmployeeRole.Deli, EmployeeRole.Unloader, EmployeeRole.Stocker
        };

        void Awake()
        {
            for (int i = 0; i < Roles.Length; i++) _counts[Roles[i]] = 0;
        }

        void OnEnable()
        {
            SubscribeSections();
        }

        void Start()
        {
            SubscribeSections();
            ClampCheckoutStaff(false);
        }

        void OnDisable()
        {
            UnsubscribeSections();
        }

        /// <summary>Binds the section source and listens for placed-lane changes.</summary>
        public void BindSections(SectionManager manager)
        {
            UnsubscribeSections();
            sections = manager;
            SubscribeSections();
        }

        void SubscribeSections()
        {
            if (sections == null || _sectionsSubscribed) return;
            sections.Changed += OnSectionsChanged;
            _sectionsSubscribed = true;
        }

        void UnsubscribeSections()
        {
            if (sections == null || !_sectionsSubscribed) return;
            sections.Changed -= OnSectionsChanged;
            _sectionsSubscribed = false;
        }

        void OnSectionsChanged()
        {
            if (ClampCheckoutStaff(true)) RaiseChanged();
        }

        /// <summary>Keeps checkout staffing inside 0..placed lanes after lane removal/load.</summary>
        public bool ClampCheckoutStaff(bool notify = true)
        {
            int count = Count(EmployeeRole.Checkout);
            int max = Max(EmployeeRole.Checkout);
            if (count <= max) return false;

            _counts[EmployeeRole.Checkout] = max;
            if (notify)
            {
                EvaluateStaffing(true);
                RaiseChanged();
            }
            return true;
        }

        public int Count(EmployeeRole role)
        {
            int value;
            return _counts.TryGetValue(role, out value) ? value : 0;
        }

        public int Max(EmployeeRole role)
        {
            if (role == EmployeeRole.Checkout)
                return sections == null ? 1 : sections.CheckoutLanes;
            return config == null ? 0 : config.MaxFor(role);
        }

        // Section-staff roles (butcher/bakery/deli) can only be hired once
        // their section is unlocked. Other roles are never section-gated.
        static bool TrySectionForRole(EmployeeRole role, out StoreSectionType section)
        {
            switch (role)
            {
                case EmployeeRole.Butcher: section = StoreSectionType.Butcher; return true;
                case EmployeeRole.Bakery: section = StoreSectionType.Bakery; return true;
                case EmployeeRole.Deli: section = StoreSectionType.Deli; return true;
                default: section = StoreSectionType.General; return false;
            }
        }

        /// <summary>False only for section roles whose section is still locked (or unbound).</summary>
        public bool IsRoleUnlocked(EmployeeRole role)
        {
            StoreSectionType section;
            if (!TrySectionForRole(role, out section)) return true;
            return sections != null && sections.IsUnlocked(section);
        }

        public bool TryHire(EmployeeRole role)
        {
            StoreSectionType requiredSection;
            if (TrySectionForRole(role, out requiredSection) && !IsRoleUnlocked(role))
            {
                Notify("Unlock the " + requiredSection + " section before hiring " + role + " staff.", NoticeKind.Warning);
                return false;
            }
            if (Count(role) >= Max(role)) return false;
            _counts[role] = Count(role) + 1;
            EvaluateStaffing(false);
            if (EmployeeHired != null) EmployeeHired(role);
            RaiseChanged();
            return true;
        }

        public bool TryFire(EmployeeRole role)
        {
            if (Count(role) <= 0) return false;
            _counts[role] = Count(role) - 1;
            EvaluateStaffing(true);
            RaiseChanged();
            return true;
        }

        public int DailyWages
        {
            get
            {
                int total = 0;
                if (config == null) return 0;
                for (int i = 0; i < Roles.Length; i++)
                    total += Count(Roles[i]) * config.WageFor(Roles[i]);
                return total;
            }
        }

        /// <summary>Checkout must have both a placed lane and an employee.</summary>
        public bool CheckoutOpen
        {
            get
            {
                return Max(EmployeeRole.Checkout) > 0 && Count(EmployeeRole.Checkout) > 0;
            }
        }

        public bool IsSectionStaffed(StoreSectionType type)
        {
            switch (type)
            {
                case StoreSectionType.General:
                case StoreSectionType.Alcohol:
                    return Count(EmployeeRole.Stocker) > 0;
                case StoreSectionType.Butcher: return Count(EmployeeRole.Butcher) > 0;
                case StoreSectionType.Bakery: return Count(EmployeeRole.Bakery) > 0;
                case StoreSectionType.Deli: return Count(EmployeeRole.Deli) > 0;
                case StoreSectionType.Checkout: return CheckoutOpen;
                default: return true;
            }
        }

        public bool CanSell(StoreSectionType type)
        {
            if (!CheckoutOpen) return false;
            if (sections != null && !sections.IsUnlocked(type)) return false;
            if (type == StoreSectionType.General || type == StoreSectionType.Alcohol)
                return Count(EmployeeRole.Stocker) > 0;
            return IsSectionStaffed(type);
        }

        /// <summary>Raises each warning only on the transition into the bad state.</summary>
        public void EvaluateStaffing(bool allowRepeat)
        {
            CheckWarn("checkout", !CheckoutOpen,
                "Checkout is closed: place a checkout lane and hire a checkout employee.", allowRepeat);

            CheckSectionWarning(StoreSectionType.Butcher, EmployeeRole.Butcher,
                "The butcher is closed due to low staffing.", allowRepeat);
            CheckSectionWarning(StoreSectionType.Bakery, EmployeeRole.Bakery,
                "The bakery is closed due to low staffing.", allowRepeat);
            CheckSectionWarning(StoreSectionType.Deli, EmployeeRole.Deli,
                "The deli is closed due to low staffing.", allowRepeat);

            bool storageOpen = sections == null || sections.IsUnlocked(StoreSectionType.Storage);
            CheckWarn("unloader", storageOpen && Count(EmployeeRole.Unloader) == 0,
                "Trucks aren't getting unloaded because you have no unloaders.", allowRepeat);
            CheckWarn("stocker", storageOpen && Count(EmployeeRole.Stocker) == 0,
                "Shelves will not be stocked because you have no stockers.", allowRepeat);
        }

        void CheckSectionWarning(StoreSectionType type, EmployeeRole role, string message, bool allowRepeat)
        {
            bool unlocked = sections == null || sections.IsUnlocked(type);
            CheckWarn(type.ToString(), unlocked && Count(role) == 0, message, allowRepeat);
        }

        void CheckWarn(string key, bool bad, string message, bool allowRepeat)
        {
            bool wasBad;
            bool known = _warned.TryGetValue(key, out wasBad);
            _warned[key] = bad;
            if (bad && (!known || !wasBad || allowRepeat)) Notify(message, NoticeKind.Warning);
        }

        public void Restore(Dictionary<EmployeeRole, int> counts)
        {
            // Replace (not merge) live counts: roles absent from the save are
            // zero, never stale values from a previous session.
            for (int i = 0; i < Roles.Length; i++) _counts[Roles[i]] = 0;
            if (counts != null)
            {
                foreach (KeyValuePair<EmployeeRole, int> pair in counts) _counts[pair.Key] = Mathf.Max(0, pair.Value);
            }
            // Legacy/tampered saves may carry staff for sections that are not
            // unlocked; those employees cannot work (or be hired) there, so
            // drop them instead of charging wages for unusable staff.
            for (int i = 0; i < Roles.Length; i++)
            {
                if (!IsRoleUnlocked(Roles[i])) _counts[Roles[i]] = 0;
            }
            ClampCheckoutStaff(false);
            _warned.Clear();
            RaiseChanged();
        }

        public Dictionary<EmployeeRole, int> Snapshot()
        {
            return new Dictionary<EmployeeRole, int>(_counts);
        }

        void Notify(string message, NoticeKind kind)
        {
            if (notices != null) notices.Notify(message, kind);
        }

        void RaiseChanged()
        {
            if (CountsChanged != null) CountsChanged();
        }
    }
}
