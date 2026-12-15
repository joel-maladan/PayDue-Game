namespace PayDue
{
    /// <summary>
    /// Rintangan yang kembali ke kondisi awal saat ruangannya di-reset
    /// (setiap kali ruangannya dimasuki, termasuk setelah respawn).
    /// </summary>
    public interface ITrenchResettable
    {
        void ResetHazard();
    }
}
