using UnityEngine;

// Kontrak umum "bisa terkena damage". Dipakai Player_Health dan Zombie_Health,
// jadi nanti serangan player / senjata cukup memanggil TakeDamage tanpa peduli targetnya.
public interface IDamageable
{
    bool IsDead { get; }
    void TakeDamage(int amount, Vector2 hitFrom);
}