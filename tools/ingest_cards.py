"""Stream-parse Cockatrice cards.xml into a queryable SQLite DB.

Stack-independent: produces mtg-lab/data/cards.db with tables for sets, cards,
legalities, and printings. Uses iterparse to bound memory on the ~53MB file.
"""
import os
import sqlite3
import xml.etree.ElementTree as ET

SRC = r"C:\Users\satis\OneDrive\Desktop\2022 PC Projects Items\Desktop Items\CockatricePortable\data\cards.xml"
HERE = os.path.dirname(os.path.abspath(__file__))
DB = os.path.join(HERE, "..", "data", "cards.db")

def clean(s):
    if s is None:
        return None
    return s.strip() or None


def build_schema(cur):
    cur.executescript(
        """
        DROP TABLE IF EXISTS sets;
        DROP TABLE IF EXISTS cards;
        DROP TABLE IF EXISTS legalities;
        DROP TABLE IF EXISTS printings;

        CREATE TABLE sets (
            code TEXT PRIMARY KEY,
            longname TEXT,
            settype TEXT,
            releasedate TEXT,
            priority INTEGER
        );

        CREATE TABLE cards (
            name TEXT,
            side TEXT,
            text TEXT,
            type TEXT,
            maintype TEXT,
            pt TEXT,
            loyalty TEXT,
            manacost TEXT,
            cmc REAL,
            colors TEXT,
            coloridentity TEXT,
            layout TEXT,
            PRIMARY KEY (name, side)
        );

        CREATE TABLE legalities (
            card_name TEXT,
            format TEXT,
            status TEXT,
            PRIMARY KEY (card_name, format)
        );

        CREATE TABLE printings (
            card_name TEXT,
            set_code TEXT,
            num TEXT,
            rarity TEXT,
            muid TEXT,
            uuid TEXT
        );
        """
    )


def main():
    if not os.path.exists(SRC):
        raise SystemExit(f"source not found: {SRC}")
    os.makedirs(os.path.dirname(DB), exist_ok=True)
    if os.path.exists(DB):
        os.remove(DB)

    con = sqlite3.connect(DB)
    cur = con.cursor()
    build_schema(cur)

    n_sets = n_cards = n_legal = n_print = 0
    ctx = ET.iterparse(SRC, events=("end",))
    for _, el in ctx:
        if el.tag == "set":
            # Only the <set> children of <sets> have <longname>; printing <set> tags are leaf nodes.
            longname = el.findtext("longname")
            if longname is not None:
                cur.execute(
                    "INSERT OR REPLACE INTO sets VALUES (?,?,?,?,?)",
                    (
                        clean(el.findtext("name")),
                        clean(longname),
                        clean(el.findtext("settype")),
                        clean(el.findtext("releasedate")),
                        int(el.findtext("priority") or 0),
                    ),
                )
                n_sets += 1
                el.clear()
        elif el.tag == "card":
            name = clean(el.findtext("name"))
            prop = el.find("prop")
            g = (lambda t: clean(prop.findtext(t)) if prop is not None else None)
            cmc_raw = g("cmc")
            try:
                cmc = float(cmc_raw) if cmc_raw is not None else None
            except ValueError:
                cmc = None
            side = g("side") or "front"
            cur.execute(
                "INSERT OR REPLACE INTO cards VALUES (?,?,?,?,?,?,?,?,?,?,?,?)",
                (
                    name, side, clean(el.findtext("text")),
                    g("type"), g("maintype"), g("pt"), g("loyalty"),
                    g("manacost"), cmc, g("colors"), g("coloridentity"), g("layout"),
                ),
            )
            n_cards += 1
            if prop is not None:
                for child in prop:
                    if child.tag.startswith("format-"):
                        fmt = child.tag[len("format-"):]
                        cur.execute(
                            "INSERT OR REPLACE INTO legalities VALUES (?,?,?)",
                            (name, fmt, clean(child.text)),
                        )
                        n_legal += 1
            for s in el.findall("set"):
                cur.execute(
                    "INSERT INTO printings VALUES (?,?,?,?,?,?)",
                    (
                        name, clean(s.text), s.get("num"), s.get("rarity"),
                        s.get("muid"), s.get("uuid"),
                    ),
                )
                n_print += 1
            el.clear()

    cur.executescript(
        """
        CREATE INDEX idx_cards_maintype ON cards(maintype);
        CREATE INDEX idx_legal_fmt ON legalities(format, status);
        CREATE INDEX idx_print_set ON printings(set_code);
        CREATE INDEX idx_print_card ON printings(card_name);
        """
    )
    con.commit()
    con.close()
    print(f"sets={n_sets} cards={n_cards} legalities={n_legal} printings={n_print}")
    print(f"DB -> {os.path.abspath(DB)}")


if __name__ == "__main__":
    main()
