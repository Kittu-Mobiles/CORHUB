-- =============================================================================
-- EstateHub — relational schema
-- PostgreSQL 15+
-- =============================================================================
--
-- This is the server-side shape of everything the Angular prototype currently
-- keeps in localStorage. Two deliberate differences from the front-end model:
--
--   1. PHOTOGRAPHS are URLs into object storage, not base64 data URLs. The
--      browser store was only ever a stand-in; a listing with six photos is
--      several megabytes and has no business sitting in a row.
--
--   2. AN ENQUIRY IS ONE ROW. The prototype copies a lead once per recipient
--      business. Here a `lead` is the customer's requirement, written once,
--      and `lead_recipient` records each business it was sent to along with
--      that business's own pipeline status. The customer's words cannot then
--      drift between copies.
--
-- Catalogue tables (service_group / service_section / service_category /
-- catalogue_service) are reference data, seeded from services-catalog.ts.
-- =============================================================================

BEGIN;

CREATE EXTENSION IF NOT EXISTS "pgcrypto";   -- gen_random_uuid()
CREATE EXTENSION IF NOT EXISTS "pg_trgm";    -- fuzzy search on titles

-- -----------------------------------------------------------------------------
-- enumerated types
-- -----------------------------------------------------------------------------

CREATE TYPE account_role       AS ENUM ('superadmin', 'owner', 'user');
CREATE TYPE moderation_status  AS ENUM ('pending', 'approved', 'rejected');
CREATE TYPE property_category  AS ENUM ('site', 'house', 'coworking');
CREATE TYPE listing_type       AS ENUM ('rent', 'sale');
CREATE TYPE area_unit          AS ENUM ('sqft', 'sqyd', 'acres');
CREATE TYPE price_type         AS ENUM ('fixed', 'from', 'quote');
CREATE TYPE lead_status        AS ENUM ('new', 'contacted', 'quoted', 'won', 'lost');
CREATE TYPE lead_urgency       AS ENUM ('immediately', 'this_week', 'this_month', 'planning');
CREATE TYPE lead_origin        AS ENUM ('category', 'service_listing', 'property');
CREATE TYPE weekday            AS ENUM ('mon', 'tue', 'wed', 'thu', 'fri', 'sat', 'sun');
CREATE TYPE moderated_entity   AS ENUM ('property', 'service_listing', 'business');

-- Reusable trigger: keeps updated_at honest without the API having to remember.
CREATE OR REPLACE FUNCTION touch_updated_at() RETURNS trigger AS $$
BEGIN
  NEW.updated_at := now();
  RETURN NEW;
END;
$$ LANGUAGE plpgsql;

-- =============================================================================
-- 1. accounts and geography
-- =============================================================================

CREATE TABLE account (
  id              uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  email           citext UNIQUE NOT NULL,
  -- Argon2id or bcrypt. Never a plaintext password, unlike the prototype.
  password_hash   text        NOT NULL,
  full_name       text        NOT NULL,
  phone           text,
  role            account_role NOT NULL DEFAULT 'user',
  initials        text,
  colour          text,
  is_active       boolean     NOT NULL DEFAULT true,
  last_login_at   timestamptz,
  created_at      timestamptz NOT NULL DEFAULT now(),
  updated_at      timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX account_role_idx ON account (role) WHERE is_active;

CREATE TRIGGER account_touch BEFORE UPDATE ON account
  FOR EACH ROW EXECUTE FUNCTION touch_updated_at();

CREATE TABLE city (
  id          text PRIMARY KEY,              -- 'hyderabad'
  name        text NOT NULL,
  state       text NOT NULL,
  -- Hint the front end uses to draw a skyline when there is no photograph.
  landmark    text,
  is_active   boolean NOT NULL DEFAULT true,
  sort_order  integer NOT NULL DEFAULT 0
);

-- =============================================================================
-- 2. the service catalogue (reference data)
-- =============================================================================

CREATE TABLE service_group (
  id          text PRIMARY KEY,              -- 'home' | 'education' | 'services'
  name        text NOT NULL,
  blurb       text,
  icon        text,
  accent      text,
  tint        text,
  line_colour text,
  sort_order  integer NOT NULL DEFAULT 0
);

CREATE TABLE service_section (
  id          bigserial PRIMARY KEY,
  group_id    text NOT NULL REFERENCES service_group(id) ON DELETE CASCADE,
  name        text NOT NULL,                 -- 'Home Services'
  tagline     text,
  band_style  text,                          -- 'rail' | 'spotlight' | 'dark'
  sort_order  integer NOT NULL DEFAULT 0,
  UNIQUE (group_id, name)
);

CREATE TABLE service_category (
  id          text PRIMARY KEY,              -- 'cleaning'
  group_id    text   NOT NULL REFERENCES service_group(id)   ON DELETE CASCADE,
  section_id  bigint NOT NULL REFERENCES service_section(id) ON DELETE CASCADE,
  name        text NOT NULL,
  tagline     text,
  icon        text,
  is_featured boolean NOT NULL DEFAULT false,
  tile_label  text,
  -- Set for the property categories, which jump to the listings screens.
  route       text,
  sort_order  integer NOT NULL DEFAULT 0
);
CREATE INDEX service_category_group_idx   ON service_category (group_id);
CREATE INDEX service_category_section_idx ON service_category (section_id);

-- One individually nameable service, e.g. 'Sofa and carpet cleaning'.
CREATE TABLE catalogue_service (
  id          bigserial PRIMARY KEY,
  category_id text NOT NULL REFERENCES service_category(id) ON DELETE CASCADE,
  name        text NOT NULL,
  sort_order  integer NOT NULL DEFAULT 0,
  UNIQUE (category_id, name)
);
CREATE INDEX catalogue_service_category_idx ON catalogue_service (category_id);

-- =============================================================================
-- 3. businesses (the owner account as a trading entity)
-- =============================================================================

CREATE TABLE business (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  -- One business per owner account today; the unique constraint is what makes
  -- that a rule rather than a habit. Drop it to allow multi-brand owners.
  owner_id       uuid UNIQUE NOT NULL REFERENCES account(id) ON DELETE CASCADE,
  trade_name     text NOT NULL,
  tagline        text,
  about          text,
  trading_since  smallint,
  phone          text,
  email          citext,
  whatsapp       text,
  address        text,
  colour         text,
  initials       text,
  -- Set by an administrator once the documents check out.
  is_verified    boolean     NOT NULL DEFAULT false,
  verified_at    timestamptz,
  verified_by    uuid REFERENCES account(id) ON DELETE SET NULL,
  created_at     timestamptz NOT NULL DEFAULT now(),
  updated_at     timestamptz NOT NULL DEFAULT now(),
  CONSTRAINT business_since_sane CHECK (trading_since IS NULL OR trading_since BETWEEN 1900 AND 2100)
);
CREATE INDEX business_verified_idx ON business (is_verified);
CREATE INDEX business_name_trgm    ON business USING gin (trade_name gin_trgm_ops);

CREATE TRIGGER business_touch BEFORE UPDATE ON business
  FOR EACH ROW EXECUTE FUNCTION touch_updated_at();

-- Cities a business will travel to. It appears nowhere else.
CREATE TABLE business_city (
  business_id uuid NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  city_id     text NOT NULL REFERENCES city(id)     ON DELETE CASCADE,
  PRIMARY KEY (business_id, city_id)
);

CREATE TABLE business_locality (
  id          bigserial PRIMARY KEY,
  business_id uuid NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  city_id     text REFERENCES city(id) ON DELETE SET NULL,
  name        text NOT NULL,
  UNIQUE (business_id, name)
);

CREATE TABLE business_hours (
  business_id uuid    NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  day         weekday NOT NULL,
  opens       time,
  closes      time,
  is_closed   boolean NOT NULL DEFAULT false,
  PRIMARY KEY (business_id, day),
  CONSTRAINT business_hours_present CHECK (is_closed OR (opens IS NOT NULL AND closes IS NOT NULL))
);

-- A category the business says it works in. Distinct from an advertised
-- listing: this is what puts them in the directory and in the lead fan-out.
CREATE TABLE business_category (
  id          bigserial PRIMARY KEY,
  business_id uuid NOT NULL REFERENCES business(id)          ON DELETE CASCADE,
  category_id text NOT NULL REFERENCES service_category(id)  ON DELETE CASCADE,
  price_from  numeric(12,2),
  price_unit  text,
  created_at  timestamptz NOT NULL DEFAULT now(),
  UNIQUE (business_id, category_id)
);
CREATE INDEX business_category_category_idx ON business_category (category_id);

-- Which of that category's services they actually do.
CREATE TABLE business_category_service (
  business_category_id bigint NOT NULL REFERENCES business_category(id)  ON DELETE CASCADE,
  service_id           bigint NOT NULL REFERENCES catalogue_service(id)  ON DELETE CASCADE,
  PRIMARY KEY (business_category_id, service_id)
);

CREATE TABLE business_photo (
  id          bigserial PRIMARY KEY,
  business_id uuid NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  url         text NOT NULL,
  alt_text    text,
  sort_order  integer NOT NULL DEFAULT 0,
  created_at  timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX business_photo_business_idx ON business_photo (business_id, sort_order);

CREATE TABLE business_document (
  id          bigserial PRIMARY KEY,
  business_id uuid NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  name        text NOT NULL,
  kind        text,                          -- 'Registration', 'Licence'
  byte_size   bigint,
  url         text NOT NULL,
  uploaded_at timestamptz NOT NULL DEFAULT now()
);

-- =============================================================================
-- 4. property listings
-- =============================================================================

CREATE TABLE property (
  id            uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  business_id   uuid NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  title         text NOT NULL,
  category      property_category NOT NULL,
  listing       listing_type      NOT NULL,
  -- Monthly for rent, total for sale.
  price         numeric(14,2) NOT NULL CHECK (price >= 0),
  locality      text,
  city_id       text NOT NULL REFERENCES city(id),
  area          numeric(12,2) CHECK (area IS NULL OR area > 0),
  area_unit     area_unit,

  beds          smallint,                    -- houses
  baths         smallint,
  furnishing    text,
  facing        text,                        -- sites
  approval      text,
  seats         smallint,                    -- co-working

  description   text,
  status        moderation_status NOT NULL DEFAULT 'pending',
  -- Deterministic fallback artwork, used when there are no photographs.
  cover_from    text,
  cover_to      text,
  view_count    integer NOT NULL DEFAULT 0,
  created_at    timestamptz NOT NULL DEFAULT now(),
  updated_at    timestamptz NOT NULL DEFAULT now(),

  -- Co-working is always a rental; the database should say so, not the UI.
  CONSTRAINT property_coworking_is_rental
    CHECK (category <> 'coworking' OR listing = 'rent'),
  CONSTRAINT property_seats_only_coworking
    CHECK (seats IS NULL OR category = 'coworking')
);
CREATE INDEX property_business_idx ON property (business_id);
CREATE INDEX property_browse_idx   ON property (status, category, city_id);
CREATE INDEX property_title_trgm   ON property USING gin (title gin_trgm_ops);

CREATE TRIGGER property_touch BEFORE UPDATE ON property
  FOR EACH ROW EXECUTE FUNCTION touch_updated_at();

CREATE TABLE property_amenity (
  property_id uuid NOT NULL REFERENCES property(id) ON DELETE CASCADE,
  amenity     text NOT NULL,
  PRIMARY KEY (property_id, amenity)
);

CREATE TABLE property_image (
  id          bigserial PRIMARY KEY,
  property_id uuid NOT NULL REFERENCES property(id) ON DELETE CASCADE,
  url         text NOT NULL,
  alt_text    text,
  sort_order  integer NOT NULL DEFAULT 0,     -- 0 is the cover
  created_at  timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX property_image_property_idx ON property_image (property_id, sort_order);

CREATE TABLE property_document (
  id          bigserial PRIMARY KEY,
  property_id uuid NOT NULL REFERENCES property(id) ON DELETE CASCADE,
  name        text NOT NULL,
  kind        text,                           -- 'Title', 'Approval', 'Encumbrance'
  byte_size   bigint,
  url         text NOT NULL,
  uploaded_at timestamptz NOT NULL DEFAULT now()
);

-- =============================================================================
-- 5. service listings (what an owner advertises, with photographs)
-- =============================================================================

CREATE TABLE service_listing (
  id           uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  business_id  uuid   NOT NULL REFERENCES business(id)         ON DELETE CASCADE,
  group_id     text   NOT NULL REFERENCES service_group(id),
  category_id  text   NOT NULL REFERENCES service_category(id),
  service_id   bigint NOT NULL REFERENCES catalogue_service(id),

  title        text NOT NULL,
  description  text NOT NULL,

  price        numeric(12,2) CHECK (price IS NULL OR price >= 0),
  price_unit   text,
  pricing      price_type NOT NULL DEFAULT 'from',

  city_id      text NOT NULL REFERENCES city(id),
  status       moderation_status NOT NULL DEFAULT 'pending',
  view_count   integer NOT NULL DEFAULT 0,
  created_at   timestamptz NOT NULL DEFAULT now(),
  updated_at   timestamptz NOT NULL DEFAULT now(),

  -- 'Price on request' is the only case allowed to carry no number.
  CONSTRAINT service_listing_price_present
    CHECK (pricing = 'quote' OR price IS NOT NULL)
);
CREATE INDEX service_listing_business_idx ON service_listing (business_id);
CREATE INDEX service_listing_browse_idx   ON service_listing (status, category_id, city_id);
CREATE INDEX service_listing_service_idx  ON service_listing (service_id);
CREATE INDEX service_listing_title_trgm   ON service_listing USING gin (title gin_trgm_ops);

CREATE TRIGGER service_listing_touch BEFORE UPDATE ON service_listing
  FOR EACH ROW EXECUTE FUNCTION touch_updated_at();

CREATE TABLE service_listing_image (
  id         bigserial PRIMARY KEY,
  listing_id uuid NOT NULL REFERENCES service_listing(id) ON DELETE CASCADE,
  url        text NOT NULL,
  alt_text   text,
  sort_order integer NOT NULL DEFAULT 0,      -- 0 is the cover
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX service_listing_image_idx ON service_listing_image (listing_id, sort_order);

CREATE TABLE service_listing_highlight (
  id         bigserial PRIMARY KEY,
  listing_id uuid NOT NULL REFERENCES service_listing(id) ON DELETE CASCADE,
  text       text NOT NULL,
  sort_order integer NOT NULL DEFAULT 0
);

CREATE TABLE service_listing_locality (
  listing_id uuid NOT NULL REFERENCES service_listing(id) ON DELETE CASCADE,
  name       text NOT NULL,
  PRIMARY KEY (listing_id, name)
);

-- =============================================================================
-- 6. enquiries
-- =============================================================================

-- What the customer wrote. Written once, never duplicated.
CREATE TABLE lead (
  id              uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  -- Set when a signed-in user posted it; null for an anonymous enquiry.
  customer_id     uuid REFERENCES account(id) ON DELETE SET NULL,
  customer_name   text NOT NULL,
  customer_phone  text NOT NULL,
  customer_email  citext,

  city_id         text NOT NULL REFERENCES city(id),
  locality        text,

  origin          lead_origin NOT NULL DEFAULT 'category',
  group_id        text   REFERENCES service_group(id),
  category_id     text   REFERENCES service_category(id),
  service_id      bigint REFERENCES catalogue_service(id),
  -- Set when the enquiry came off a specific listing rather than a category.
  listing_id      uuid REFERENCES service_listing(id) ON DELETE SET NULL,
  property_id     uuid REFERENCES property(id)        ON DELETE SET NULL,

  requirement     text NOT NULL,
  budget_note     text,
  urgency         lead_urgency NOT NULL DEFAULT 'this_week',
  created_at      timestamptz  NOT NULL DEFAULT now(),

  -- A property enquiry must name a property, and so on for the other origins.
  CONSTRAINT lead_origin_target CHECK (
    (origin = 'property'        AND property_id IS NOT NULL) OR
    (origin = 'service_listing' AND listing_id  IS NOT NULL) OR
    (origin = 'category'        AND category_id IS NOT NULL)
  )
);
CREATE INDEX lead_created_idx  ON lead (created_at DESC);
CREATE INDEX lead_category_idx ON lead (category_id, city_id);

-- The fan-out. One row per business the requirement was sent to, carrying
-- that business's own pipeline state.
CREATE TABLE lead_recipient (
  id           uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  lead_id      uuid NOT NULL REFERENCES lead(id)     ON DELETE CASCADE,
  business_id  uuid NOT NULL REFERENCES business(id) ON DELETE CASCADE,
  status       lead_status NOT NULL DEFAULT 'new',
  is_seen      boolean     NOT NULL DEFAULT false,
  seen_at      timestamptz,
  -- When the business first moved it off 'new'. Response time comes from this.
  responded_at timestamptz,
  closed_at    timestamptz,
  created_at   timestamptz NOT NULL DEFAULT now(),
  updated_at   timestamptz NOT NULL DEFAULT now(),
  UNIQUE (lead_id, business_id)
);
CREATE INDEX lead_recipient_inbox_idx ON lead_recipient (business_id, status, created_at DESC);
CREATE INDEX lead_recipient_unseen_idx ON lead_recipient (business_id) WHERE NOT is_seen;

CREATE TRIGGER lead_recipient_touch BEFORE UPDATE ON lead_recipient
  FOR EACH ROW EXECUTE FUNCTION touch_updated_at();

-- Private working notes. They belong to the recipient, not to the enquiry,
-- so one business can never read another's notes on the same lead.
CREATE TABLE lead_note (
  id                bigserial PRIMARY KEY,
  lead_recipient_id uuid NOT NULL REFERENCES lead_recipient(id) ON DELETE CASCADE,
  author_id         uuid REFERENCES account(id) ON DELETE SET NULL,
  body              text NOT NULL,
  created_at        timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX lead_note_recipient_idx ON lead_note (lead_recipient_id, created_at);

-- =============================================================================
-- 7. moderation audit
-- =============================================================================

-- Who approved what, and when. The prototype simply overwrites a status; a
-- real platform has to be able to answer "why is this live?".
CREATE TABLE moderation_event (
  id          bigserial PRIMARY KEY,
  entity      moderated_entity NOT NULL,
  entity_id   uuid NOT NULL,
  from_status moderation_status,
  to_status   moderation_status NOT NULL,
  actor_id    uuid REFERENCES account(id) ON DELETE SET NULL,
  reason      text,
  created_at  timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX moderation_event_entity_idx ON moderation_event (entity, entity_id, created_at DESC);

-- =============================================================================
-- 8. views behind the Super Admin dashboard
-- =============================================================================

-- One row per business with the counts the Businesses screen shows.
CREATE VIEW v_business_summary AS
SELECT
  b.id                                        AS business_id,
  b.owner_id,
  b.trade_name,
  b.is_verified,
  COUNT(DISTINCT p.id)                        AS property_count,
  COUNT(DISTINCT sl.id)                       AS listing_count,
  COUNT(DISTINCT bc.id)                       AS category_count,
  COUNT(DISTINCT lr.id)                       AS lead_count,
  COUNT(DISTINCT lr.id) FILTER (WHERE lr.status = 'won')  AS won_count,
  COUNT(DISTINCT lr.id) FILTER (WHERE lr.status = 'new')  AS open_count
FROM business b
LEFT JOIN property          p  ON p.business_id  = b.id
LEFT JOIN service_listing   sl ON sl.business_id = b.id
LEFT JOIN business_category bc ON bc.business_id = b.id
LEFT JOIN lead_recipient    lr ON lr.business_id = b.id
GROUP BY b.id;

-- Enquiries per day, for the dashboard trend line.
CREATE VIEW v_leads_per_day AS
SELECT date_trunc('day', created_at)::date AS day,
       COUNT(*)                            AS lead_count
FROM lead
GROUP BY 1
ORDER BY 1;

-- New listings per day, both kinds together.
CREATE VIEW v_submissions_per_day AS
SELECT day, SUM(n) AS submission_count FROM (
  SELECT date_trunc('day', created_at)::date AS day, COUNT(*) AS n
  FROM property GROUP BY 1
  UNION ALL
  SELECT date_trunc('day', created_at)::date AS day, COUNT(*) AS n
  FROM service_listing GROUP BY 1
) x
GROUP BY day
ORDER BY day;

-- Catalogue coverage: categories that have at least one live listing.
CREATE VIEW v_catalogue_coverage AS
SELECT
  g.id   AS group_id,
  g.name AS group_name,
  COUNT(DISTINCT c.id)                                     AS category_total,
  COUNT(DISTINCT sl.category_id)                           AS category_covered
FROM service_group g
JOIN service_category c ON c.group_id = g.id
LEFT JOIN service_listing sl
       ON sl.category_id = c.id AND sl.status = 'approved'
GROUP BY g.id, g.name;

-- Which categories actually bring in enquiries.
CREATE VIEW v_category_demand AS
SELECT c.id AS category_id, c.name AS category_name, g.id AS group_id,
       COUNT(l.id) AS lead_count
FROM service_category c
JOIN service_group g ON g.id = c.group_id
LEFT JOIN lead l ON l.category_id = c.id
GROUP BY c.id, c.name, g.id
ORDER BY lead_count DESC;

-- Response performance per business — the number that should drive ranking.
CREATE VIEW v_business_responsiveness AS
SELECT
  business_id,
  COUNT(*)                                                   AS total_leads,
  COUNT(*) FILTER (WHERE status <> 'new')                    AS answered,
  ROUND(100.0 * COUNT(*) FILTER (WHERE status <> 'new')
        / NULLIF(COUNT(*), 0), 1)                            AS response_rate,
  AVG(EXTRACT(EPOCH FROM (responded_at - created_at)) / 3600)
    FILTER (WHERE responded_at IS NOT NULL)                  AS avg_response_hours
FROM lead_recipient
GROUP BY business_id;

COMMIT;

-- =============================================================================
-- Notes for the API layer
-- =============================================================================
--
-- LEAD FAN-OUT. Posting a requirement is one transaction:
--
--   INSERT INTO lead (...) RETURNING id;
--   INSERT INTO lead_recipient (lead_id, business_id)
--   SELECT :lead_id, bc.business_id
--   FROM business_category bc
--   JOIN business b  ON b.id = bc.business_id
--   JOIN business_city bcity ON bcity.business_id = b.id
--   WHERE bc.category_id = :category_id
--     AND bcity.city_id  = :city_id;
--
-- RESPONSE TIME. Set lead_recipient.responded_at the first time status leaves
-- 'new', and never overwrite it — otherwise the average is meaningless.
--
-- IMAGES. Upload to object storage from the client with a pre-signed URL, then
-- POST the returned key. Keep the browser-side downscale (1000px, JPEG 0.72)
-- that image.service.ts already does; it is what makes uploads survive a poor
-- connection.
--
-- ROW-LEVEL SECURITY. If the API runs as one database role, enforce ownership
-- in the service layer. If each request sets a session role, RLS policies on
-- business_id / owner_id are the safer route.
-- =============================================================================
