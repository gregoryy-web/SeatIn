using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace SeatIn;

/// <summary>The checkout can not continue (wrong PIN limit, no balance, expired...). The screen shows a failure page.</summary>
public class GatewayFailedException : UserException
{
    public GatewayFailedException(string message) : base(message) { }
}

public sealed record GatewayTxn(int TxnId, string TxnRef, int ReservationId, string Provider, decimal Amount, string BookingRef);

public sealed record WalletInfo(string OwnerName, string Mobile, decimal Balance);

/// <summary>
/// SeatInPay: a simulated payment gateway with its own wallets and transaction ledger (tables gw_wallet and
/// gw_transaction). It runs the same steps a real wallet does: mobile number, SMS code, PIN, balance check,
/// success or failure, and refunds. No real money is ever moved.
/// </summary>
public static class PayGateway
{
    public const int CheckoutMinutes = 10;
    public const int OtpMinutes = 2;
    public const int OtpResendSeconds = 30;
    public const int MaxAttempts = 3;

    public static int PinLength(string provider) => provider == "MariBank" ? 6 : 4;

    public static string NormalizeMobile(string mobile)
    {
        mobile = mobile.Trim().Replace(" ", "").Replace("-", "");
        return mobile.StartsWith("+63") ? "0" + mobile.Substring(3) : mobile;
    }

    private static string Mask(string mobile) =>
        mobile.Length >= 8 ? mobile.Substring(0, 4) + "***" + mobile.Substring(mobile.Length - 4) : mobile;

    // ------------------------------------------------------------------ internal row
    private sealed class TxnRow
    {
        public int Id;
        public string Ref = "";
        public int ReservationId;
        public string Provider = "";
        public decimal Amount;
        public string Status = "";
        public int? WalletId;
        public string? OtpHash;
        public bool OtpExpired;
        public int OtpAttempts;
        public int PinAttempts;
        public bool Expired;
        public int OtpAgeSeconds = 9999;
    }

    private static TxnRow GetTxn(MySqlConnection conn, MySqlTransaction? tx, int txnId, bool forUpdate)
    {
        using var c = Data.Cmd(conn, tx,
            @"SELECT t.txn_id, t.txn_ref, t.reservation_id, t.provider, t.amount, t.status, t.wallet_id, t.otp_hash,
                     (t.otp_expires IS NOT NULL AND t.otp_expires < NOW()),
                     t.otp_attempts, t.pin_attempts, (t.expires_at < NOW()),
                     COALESCE(TIMESTAMPDIFF(SECOND, t.otp_sent_at, NOW()), 9999),
                     rv.user_id
              FROM gw_transaction t JOIN reservation rv ON rv.reservation_id = t.reservation_id
              WHERE t.txn_id = @t" + (forUpdate ? " FOR UPDATE" : ""), ("t", txnId));
        using var rd = c.ExecuteReader();
        if (!rd.Read()) throw new UserException("Checkout not found.");

        int? owner = rd.IsDBNull(13) ? null : Convert.ToInt32(rd.GetValue(13));
        if (!Session.IsAdmin && owner != Session.UserId) throw new UnauthorizedAccessException();

        return new TxnRow
        {
            Id = Convert.ToInt32(rd.GetValue(0)),
            Ref = rd.GetString(1),
            ReservationId = Convert.ToInt32(rd.GetValue(2)),
            Provider = rd.GetString(3),
            Amount = rd.GetDecimal(4),
            Status = rd.GetString(5),
            WalletId = rd.IsDBNull(6) ? null : Convert.ToInt32(rd.GetValue(6)),
            OtpHash = rd.IsDBNull(7) ? null : rd.GetString(7),
            OtpExpired = Convert.ToInt32(rd.GetValue(8)) == 1,
            OtpAttempts = Convert.ToInt32(rd.GetValue(9)),
            PinAttempts = Convert.ToInt32(rd.GetValue(10)),
            Expired = Convert.ToInt32(rd.GetValue(11)) == 1,
            OtpAgeSeconds = Convert.ToInt32(rd.GetValue(12))
        };
    }

    private static void SetClosed(MySqlConnection conn, int txnId, string status, string reason)
    {
        using var c = Data.Cmd(conn, null,
            @"UPDATE gw_transaction SET status = @s, failure_reason = @r, completed_at = NOW()
              WHERE txn_id = @t AND status IN ('Created', 'OtpSent', 'OtpVerified')",
            ("s", status), ("r", reason), ("t", txnId));
        c.ExecuteNonQuery();
    }

    private static void EnsureOpen(MySqlConnection conn, TxnRow r)
    {
        if (r.Status == "Succeeded" || r.Status == "Refunded")
            throw new UserException("This payment is already complete.");
        if (r.Status == "Failed" || r.Status == "Cancelled" || r.Status == "Expired")
            throw new GatewayFailedException("This checkout is closed. Please start a new payment.");
        if (r.Expired)
        {
            SetClosed(conn, r.Id, "Expired", "Checkout timed out");
            throw new GatewayFailedException("This checkout timed out. Please start a new payment.");
        }
    }

    private static string HashOtp(string txnRef, string otp) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(txnRef + ":" + otp)));

    // ------------------------------------------------------------------ steps
    /// <summary>Step 0: the merchant (SeatIn) opens a checkout for an unpaid booking.</summary>
    public static GatewayTxn CreateTransaction(MySqlConnection conn, int reservationId, string provider)
    {
        Session.RequireLogin();
        if (!Data.IsGateway(provider)) throw new UserException("Please choose GCash or MariBank.");

        var info = Data.ReservationPayInfo(conn, reservationId);
        if (info.Status != "Pending")
            throw new UserException("This booking can no longer be paid (" + info.Status + ").");

        using (var old = Data.Cmd(conn, null,
            @"UPDATE gw_transaction SET status = 'Cancelled', failure_reason = 'Replaced by a new checkout', completed_at = NOW()
              WHERE reservation_id = @r AND status IN ('Created', 'OtpSent', 'OtpVerified')", ("r", reservationId)))
        {
            old.ExecuteNonQuery();
        }

        string txnRef = "GW-" + (provider == "GCash" ? "GC" : "MB") + "-" + DateTime.Now.ToString("yyMMddHHmmss") +
                        "-" + RandomNumberGenerator.GetInt32(1000, 10000);
        int id;
        using (var ins = Data.Cmd(conn, null,
            @"INSERT INTO gw_transaction (txn_ref, reservation_id, provider, amount, status, created_at, expires_at)
              VALUES (@ref, @r, @p, @a, 'Created', NOW(), DATE_ADD(NOW(), INTERVAL " + CheckoutMinutes + " MINUTE))",
            ("ref", txnRef), ("r", reservationId), ("p", provider), ("a", info.Fare)))
        {
            ins.ExecuteNonQuery();
            id = (int)ins.LastInsertedId;
        }

        // keep the seat while the customer is paying
        using (var hold = Data.Cmd(conn, null,
            "UPDATE seat SET lock_expiry = DATE_ADD(NOW(), INTERVAL " + Data.GatewayHoldMinutes + " MINUTE) " +
            "WHERE reservation_id = @r AND status = 'Locked'", ("r", reservationId)))
        {
            hold.ExecuteNonQuery();
        }
        return new GatewayTxn(id, txnRef, reservationId, provider, info.Fare, info.Reference);
    }

    /// <summary>Step 1: the customer enters a mobile number. Returns the code that the SMS carries.</summary>
    public static string RequestOtp(MySqlConnection conn, int txnId, string mobile)
    {
        string? bad = Rules.Contact(mobile);
        if (bad != null) throw new UserException(bad);
        mobile = NormalizeMobile(mobile);

        var row = GetTxn(conn, null, txnId, false);
        EnsureOpen(conn, row);
        if (row.Status == "OtpSent" && row.OtpAgeSeconds < OtpResendSeconds)
            throw new UserException("Please wait " + (OtpResendSeconds - row.OtpAgeSeconds) + " seconds before asking for a new code.");

        int walletId;
        using (var w = Data.Cmd(conn, null,
            "SELECT wallet_id FROM gw_wallet WHERE provider = @p AND mobile_no = @m",
            ("p", row.Provider), ("m", mobile)))
        {
            object? o = w.ExecuteScalar();
            if (o == null)
                throw new UserException("We could not find a " + row.Provider + " account with that number.");
            walletId = Convert.ToInt32(o);
        }

        string otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        using var up = Data.Cmd(conn, null,
            @"UPDATE gw_transaction SET wallet_id = @w, status = 'OtpSent', otp_hash = @h,
                     otp_expires = DATE_ADD(NOW(), INTERVAL " + OtpMinutes + @" MINUTE), otp_sent_at = NOW(), otp_attempts = 0
              WHERE txn_id = @t",
            ("w", walletId), ("h", HashOtp(row.Ref, otp)), ("t", txnId));
        up.ExecuteNonQuery();
        return otp;
    }

    /// <summary>Step 2: the customer types the SMS code.</summary>
    public static void VerifyOtp(MySqlConnection conn, int txnId, string code)
    {
        code = code.Trim();
        var row = GetTxn(conn, null, txnId, false);
        EnsureOpen(conn, row);
        if (row.Status != "OtpSent" || row.OtpHash == null)
            throw new UserException("Please ask for a code first.");
        if (row.OtpExpired)
            throw new UserException("That code expired. Ask for a new one.");
        if (code.Length != 6 || !code.All(char.IsDigit))
            throw new UserException("The code has 6 digits.");

        if (HashOtp(row.Ref, code) == row.OtpHash)
        {
            using var ok = Data.Cmd(conn, null,
                "UPDATE gw_transaction SET status = 'OtpVerified', pin_attempts = 0 WHERE txn_id = @t", ("t", txnId));
            ok.ExecuteNonQuery();
            return;
        }

        int attempts = row.OtpAttempts + 1;
        if (attempts >= MaxAttempts)
        {
            SetClosed(conn, txnId, "Failed", "Too many wrong codes");
            throw new GatewayFailedException("Too many wrong codes. This payment was stopped to keep your account safe.");
        }
        using (var bump = Data.Cmd(conn, null,
            "UPDATE gw_transaction SET otp_attempts = @a WHERE txn_id = @t", ("a", attempts), ("t", txnId)))
        {
            bump.ExecuteNonQuery();
        }
        throw new UserException("Wrong code. " + (MaxAttempts - attempts) + " attempt(s) left.");
    }

    public static WalletInfo GetWallet(MySqlConnection conn, int txnId)
    {
        var row = GetTxn(conn, null, txnId, false);
        if (row.WalletId == null) throw new UserException("Please log in first.");
        using var c = Data.Cmd(conn, null,
            "SELECT owner_name, mobile_no, balance FROM gw_wallet WHERE wallet_id = @w", ("w", row.WalletId));
        using var rd = c.ExecuteReader();
        if (!rd.Read()) throw new UserException("Account not found.");
        return new WalletInfo(rd.GetString(0), rd.GetString(1), rd.GetDecimal(2));
    }

    /// <summary>
    /// Step 3: PIN, balance check, debit, ledger entry and the booking's ticket, all in one transaction.
    /// Either everything happens or nothing does.
    /// </summary>
    public static string Pay(MySqlConnection conn, int txnId, string pin)
    {
        var row = GetTxn(conn, null, txnId, false);
        EnsureOpen(conn, row);
        if (row.Status != "OtpVerified" || row.WalletId == null)
            throw new UserException("Please verify the SMS code first.");
        if (pin.Length != PinLength(row.Provider) || !pin.All(char.IsDigit))
            throw new UserException("Your PIN has " + PinLength(row.Provider) + " digits.");

        string pinHash;
        using (var w = Data.Cmd(conn, null, "SELECT pin_hash FROM gw_wallet WHERE wallet_id = @w", ("w", row.WalletId)))
            pinHash = Convert.ToString(w.ExecuteScalar()) ?? "";

        if (!BCrypt.Net.BCrypt.Verify(pin, pinHash))
        {
            int attempts = row.PinAttempts + 1;
            if (attempts >= MaxAttempts)
            {
                SetClosed(conn, txnId, "Failed", "Too many wrong PINs");
                throw new GatewayFailedException("Too many wrong PIN attempts. This payment was stopped to keep your account safe.");
            }
            using (var bump = Data.Cmd(conn, null,
                "UPDATE gw_transaction SET pin_attempts = @a WHERE txn_id = @t", ("a", attempts), ("t", txnId)))
            {
                bump.ExecuteNonQuery();
            }
            throw new UserException("Wrong PIN. " + (MaxAttempts - attempts) + " attempt(s) left.");
        }

        string? failure = null;
        string? ticketNo = null;
        using (var tx = conn.BeginTransaction())
        {
            try
            {
                var locked = GetTxn(conn, tx, txnId, true);
                if (locked.Status != "OtpVerified")
                    throw new UserException("This payment is no longer open.");

                using (var debit = Data.Cmd(conn, tx,
                    "UPDATE gw_wallet SET balance = balance - @a WHERE wallet_id = @w AND balance >= @a",
                    ("a", locked.Amount), ("w", locked.WalletId)))
                {
                    if (debit.ExecuteNonQuery() != 1)
                        throw new GatewayFailedException("Insufficient balance in your " + locked.Provider + " wallet.");
                }

                using (var done = Data.Cmd(conn, tx,
                    "UPDATE gw_transaction SET status = 'Succeeded', completed_at = NOW() WHERE txn_id = @t", ("t", txnId)))
                {
                    done.ExecuteNonQuery();
                }

                ticketNo = Data.FinalizeIn(conn, tx, locked.ReservationId, locked.Provider, locked.Ref, false);
                tx.Commit();
            }
            catch (UserException ex)
            {
                tx.Rollback();
                failure = ex.Message;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        if (ticketNo != null) return ticketNo;

        // nothing was charged: close the checkout and tell the screen
        SetClosed(conn, txnId, "Failed", failure ?? "Payment failed");
        throw new GatewayFailedException((failure ?? "The payment failed.") + " You were not charged.");
    }

    /// <summary>The customer closed the checkout without paying.</summary>
    public static void CancelTransaction(MySqlConnection conn, int txnId)
    {
        SetClosed(conn, txnId, "Cancelled", "Customer closed the checkout");
    }
}
