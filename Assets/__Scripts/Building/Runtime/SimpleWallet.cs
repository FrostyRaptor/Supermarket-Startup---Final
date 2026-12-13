using System;
using UnityEngine;

namespace Supermarket.Building
{
  /// <summary>
  /// Minimal economy hook so costs on definitions have an effect.
  /// Replace or extend for the real economy later.
  /// </summary>
  public class SimpleWallet : MonoBehaviour, IBuildEconomy
  {
    [SerializeField] int startingBalance = 1000;

    public int Balance { get; private set; }

    /// <summary>True while the wallet is overdrawn.</summary>
    public bool IsInDebt { get { return Balance < 0; } }

    /// <summary>Raised whenever the balance changes.</summary>
    public event Action<int> BalanceChanged;

    protected virtual void Awake()
    {
      Initialize(startingBalance);
    }

    /// <summary>Sets the balance, e.g. for tests or a new game. Debt is clamped to zero.</summary>
    public void Initialize(int balance)
    {
      AssignBalance(Mathf.Max(0, balance));
    }

    /// <summary>
    /// Applies a charge that is always paid, even when it pushes the balance
    /// below zero. Used for mandatory costs such as payroll so the player can
    /// actually go bankrupt.
    /// </summary>
    public void Charge(int amount)
    {
      if (amount <= 0) return;
      AssignBalance(Balance - amount);
    }

    public bool CanAfford(int amount)
    {
      return amount <= 0 || Balance >= amount;
    }

    public bool TrySpend(int amount)
    {
      if (amount <= 0) return true;
      if (Balance < amount) return false;

      Balance -= amount;
      RaiseBalanceChanged();
      return true;
    }

    public void Add(int amount)
    {
      Balance += Mathf.Max(0, amount);
      RaiseBalanceChanged();
    }

    /// <summary>Assigns a balance directly, preserving negative (debt) values.</summary>
    protected void AssignBalance(int balance)
    {
      Balance = balance;
      RaiseBalanceChanged();
    }

    void RaiseBalanceChanged()
    {
      if (BalanceChanged != null) BalanceChanged(Balance);
    }
  }
}
