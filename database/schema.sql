-- =============================================================================
-- Supply Chain Financing Platform - PostgreSQL 16 Schema
-- Normalized 3NF Core and Immutable Append-Only Double-Entry Ledger
-- =============================================================================

CREATE EXTENSION IF NOT EXISTS "pgcrypto";

-- 1. USERS (SMEs, Investors, Admins - NO mutable balance column)
CREATE TABLE users (
    user_id        UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    email          VARCHAR(255) NOT NULL UNIQUE,
    password_hash  TEXT NOT NULL,
    full_name      VARCHAR(150) NOT NULL,
    role           VARCHAR(20) NOT NULL
                   CHECK (role IN ('SME', 'INVESTOR', 'ADMIN')),
    kra_pin        VARCHAR(20) UNIQUE,
    kyc_status     VARCHAR(20) NOT NULL DEFAULT 'PENDING'
                   CHECK (kyc_status IN ('PENDING', 'VERIFIED', 'REJECTED')),
    created_at     TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 2. CORPORATE_BUYERS (Admin-managed debtors; no portal login required)
CREATE TABLE corporate_buyers (
    buyer_id         UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    company_name     VARCHAR(200) NOT NULL,
    kra_pin          VARCHAR(20) NOT NULL UNIQUE,
    industry_sector  VARCHAR(100) NOT NULL,
    payment_terms_days INTEGER NOT NULL DEFAULT 30 CHECK (payment_terms_days BETWEEN 1 AND 180),
    avg_delay_days   NUMERIC(6, 2) NOT NULL DEFAULT 0.00,
    settled_count    INTEGER NOT NULL DEFAULT 0 CHECK (settled_count >= 0),
    created_at       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 3. INVOICES (eTIMS-verified receivables + XGBoost delay prediction)
CREATE TABLE invoices (
    invoice_id            UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    sme_user_id           UUID NOT NULL REFERENCES users(user_id),
    buyer_id              UUID NOT NULL REFERENCES corporate_buyers(buyer_id),
    invoice_number        VARCHAR(100) NOT NULL UNIQUE,
    face_value            NUMERIC(14, 2) NOT NULL CHECK (face_value > 0),
    issue_date            DATE NOT NULL,
    due_date              DATE NOT NULL,
    etims_control_hash    CHAR(64) NOT NULL UNIQUE,
    predicted_delay_days  NUMERIC(6, 2),
    risk_tier             VARCHAR(20)
                          CHECK (risk_tier IN ('LOW', 'MODERATE', 'HIGH')),
    status                VARCHAR(30) NOT NULL DEFAULT 'DRAFT'
                          CHECK (status IN (
                              'DRAFT', 'VERIFIED', 'AUCTION_OPEN',
                              'FUNDED_ESCROW', 'DISBURSED', 'SETTLED'
                          )),
    settled_at            TIMESTAMPTZ,
    created_at            TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_invoice_dates CHECK (due_date >= issue_date)
);

CREATE INDEX idx_invoices_sme ON invoices(sme_user_id);
CREATE INDEX idx_invoices_buyer ON invoices(buyer_id);
CREATE INDEX idx_invoices_status ON invoices(status);

-- 4. AUCTIONS & 5. BIDS (Deterministic Single-Winner Discount Auction)
CREATE TABLE auctions (
    auction_id             UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    invoice_id             UUID NOT NULL UNIQUE REFERENCES invoices(invoice_id),
    max_discount_rate      NUMERIC(5, 4) NOT NULL
                           CHECK (max_discount_rate > 0 AND max_discount_rate < 1),
    winning_discount_rate  NUMERIC(5, 4)
                           CHECK (winning_discount_rate > 0 AND winning_discount_rate < 1),
    winning_bid_id         UUID,
    opens_at               TIMESTAMPTZ NOT NULL,
    closes_at              TIMESTAMPTZ NOT NULL,
    status                 VARCHAR(20) NOT NULL DEFAULT 'OPEN'
                           CHECK (status IN ('OPEN', 'CLEARED', 'EXPIRED', 'CANCELLED')),
    CONSTRAINT chk_auction_window CHECK (closes_at > opens_at)
);

CREATE TABLE bids (
    bid_id                 UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    auction_id             UUID NOT NULL REFERENCES auctions(auction_id),
    investor_user_id       UUID NOT NULL REFERENCES users(user_id),
    offered_discount_rate  NUMERIC(5, 4) NOT NULL
                           CHECK (offered_discount_rate > 0 AND offered_discount_rate < 1),
    net_payout_amount      NUMERIC(14, 2) NOT NULL CHECK (net_payout_amount > 0),
    status                 VARCHAR(20) NOT NULL DEFAULT 'PENDING'
                           CHECK (status IN ('PENDING', 'WON', 'OUTBID', 'CANCELLED')),
    placed_at              TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

ALTER TABLE auctions
    ADD CONSTRAINT fk_auctions_winning_bid
    FOREIGN KEY (winning_bid_id) REFERENCES bids(bid_id);

CREATE INDEX idx_bids_auction_rate ON bids(auction_id, offered_discount_rate ASC);
CREATE INDEX idx_bids_investor ON bids(investor_user_id);

-- 6. LEDGER_ACCOUNTS (Segregated Logical Wallets + System Accounts)
CREATE TABLE ledger_accounts (
    account_id    UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id       UUID REFERENCES users(user_id),
    account_type  VARCHAR(30) NOT NULL
                  CHECK (account_type IN (
                      'INVESTOR_AVAILABLE',
                      'INVESTOR_ESCROW',
                      'SME_PAYOUT',
                      'PAYSTACK_CLEARING',
                      'PLATFORM_REVENUE'
                  )),
    currency      CHAR(3) NOT NULL DEFAULT 'KES',
    created_at    TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_user_account_type UNIQUE (user_id, account_type, currency)
);

INSERT INTO ledger_accounts (user_id, account_type, currency)
VALUES
    (NULL, 'PAYSTACK_CLEARING', 'KES'),
    (NULL, 'PLATFORM_REVENUE',  'KES');

-- 7. LEDGER_TRANSACTIONS (Business Events + Paystack Webhook Idempotency)
CREATE TABLE ledger_transactions (
    transaction_id   UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    invoice_id       UUID REFERENCES invoices(invoice_id),
    paystack_tx_ref  VARCHAR(100) UNIQUE,
    tx_type          VARCHAR(30) NOT NULL
                     CHECK (tx_type IN (
                         'DEPOSIT', 'ESCROW_LOCK', 'ESCROW_RELEASE',
                         'DISBURSEMENT', 'SETTLEMENT', 'PLATFORM_FEE'
                     )),
    description      TEXT,
    created_at       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX idx_ledger_tx_invoice ON ledger_transactions(invoice_id);

-- 8. LEDGER_ENTRIES (Immutable Append-Only Debit/Credit Postings)
CREATE TABLE ledger_entries (
    entry_id        UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    transaction_id  UUID NOT NULL REFERENCES ledger_transactions(transaction_id),
    account_id      UUID NOT NULL REFERENCES ledger_accounts(account_id),
    direction       VARCHAR(6) NOT NULL CHECK (direction IN ('DEBIT', 'CREDIT')),
    amount          NUMERIC(14, 2) NOT NULL CHECK (amount > 0),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX idx_ledger_entries_account ON ledger_entries(account_id);
CREATE INDEX idx_ledger_entries_tx ON ledger_entries(transaction_id);

-- Immutability Guard: Block UPDATE and DELETE at the database engine level
CREATE OR REPLACE FUNCTION prevent_ledger_mutation()
RETURNS TRIGGER AS $$
BEGIN
    RAISE EXCEPTION 'Ledger records are immutable; insert a compensating reversal entry instead.';
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER trg_ledger_entries_immutable
    BEFORE UPDATE OR DELETE ON ledger_entries
    FOR EACH ROW EXECUTE FUNCTION prevent_ledger_mutation();

CREATE TRIGGER trg_ledger_transactions_immutable
    BEFORE UPDATE OR DELETE ON ledger_transactions
    FOR EACH ROW EXECUTE FUNCTION prevent_ledger_mutation();

-- Double-Entry Invariant: Enforce SUM(DEBIT) = SUM(CREDIT) at COMMIT
CREATE OR REPLACE FUNCTION verify_double_entry_balance()
RETURNS TRIGGER AS $$
DECLARE
    v_debits  NUMERIC(14, 2);
    v_credits NUMERIC(14, 2);
BEGIN
    SELECT
        COALESCE(SUM(CASE WHEN direction = 'DEBIT'  THEN amount ELSE 0 END), 0),
        COALESCE(SUM(CASE WHEN direction = 'CREDIT' THEN amount ELSE 0 END), 0)
    INTO v_debits, v_credits
    FROM ledger_entries
    WHERE transaction_id = NEW.transaction_id;

    IF v_debits <> v_credits OR v_debits = 0 THEN
        RAISE EXCEPTION 'Unbalanced ledger transaction %: debits=%, credits=%',
            NEW.transaction_id, v_debits, v_credits;
    END IF;

    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER trg_verify_double_entry
    AFTER INSERT ON ledger_entries
    DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION verify_double_entry_balance();

-- Derived Balances VIEW (Zero Drift - Computed from Immutable Entries)
CREATE VIEW account_balances AS
SELECT
    la.account_id,
    la.user_id,
    la.account_type,
    la.currency,
    COALESCE(
        SUM(CASE WHEN le.direction = 'CREDIT' THEN le.amount ELSE -le.amount END),
        0.00
    ) AS balance
FROM ledger_accounts la
LEFT JOIN ledger_entries le ON le.account_id = la.account_id
GROUP BY la.account_id, la.user_id, la.account_type, la.currency;