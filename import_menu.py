import json
import re
from pathlib import Path

root = Path(__file__).resolve().parent
files = [
    root / "pos_menu_extracted.txt",
    root / "deepseek_text_20261221_bc6c2e.txt",
    root / "gemini-code-1797871052309.txt",
    root / "deepseek_text_20261221_46fb2c.txt",
]

dict_exact = {
    "口水鸡": "Poached Chicken in Spicy Sauce",
    "夫妻肺片": "Sliced Beef and Beef Offal",
    "手撕五香牛肉": "Shredded Five-Spice Beef",
    "爽口牛肉": "Refreshing Beef Salad",
    "拍黄瓜": "Smashed Cucumber",
    "麻婆豆腐": "Mapo Tofu",
    "鱼香肉丝": "Shredded Pork with Garlic Sauce",
    "湖南小炒肉": "Hunan Stir-Fried Pork",
    "回锅肉": "Twice-Cooked Pork",
    "宫保鸡丁": "Kung Pao Chicken",
    "辣子鸡": "Dry-Fried Spicy Chicken",
    "糖醋排骨": "Sweet and Sour Spare Ribs",
    "红烧排骨": "Braised Spare Ribs",
    "红烧肉土豆": "Braised Pork with Potatoes",
    "土豆烧牛腩": "Braised Beef with Potatoes",
    "番茄炒鸡蛋": "Tomato and Egg",
    "炒土豆丝": "Stir-Fried Shredded Potato",
    "酸辣土豆丝": "Hot and Sour Shredded Potato",
    "蚂蚁上树": "Ants Climbing a Tree",
    "东北乱炖": "Northeast Mixed Vegetable Stew",
    "糖醋鱼块": "Sweet and Sour Fish",
    "清蒸鲈鱼": "Steamed Sea Bass",
    "水煮鱼": "Poached Fish in Chili Oil",
    "酸菜鱼": "Pickled Cabbage Fish",
    "清炒菠菜": "Stir-Fried Spinach",
    "蒜蓉西兰花": "Garlic Broccoli",
    "蚝油油麦菜": "Cabbage Lettuce with Oyster Sauce",
    "白饭": "Steamed Rice",
    "扬州炒饭": "Yangzhou Fried Rice",
    "炸酱面": "Zhajiang Noodles",
    "担担面": "Dan Dan Noodles",
    "馒头": "Steamed Buns",
    "皮蛋瘦肉粥": "Century Egg and Pork Congee",
    "酸辣汤": "Hot and Sour Soup",
    "云吞汤": "Wonton Soup",
    "西湖牛肉羹": "West Lake Beef Soup",
    "素春卷": "Vegetarian Spring Rolls",
    "虾片": "Prawn Crackers",
    "椒盐豆腐": "Salt and Pepper Tofu",
    "腰果鸡": "Chicken with Cashew Nuts",
    "宫保牛": "Kung Pao Beef",
    "蚝油牛": "Beef with Oyster Sauce",
    "咖喱牛": "Curried Beef",
    "干牛丝": "Stir-Fried Shredded Dry Beef",
    "豉椒牛": "Beef with Black Bean and Green Pepper",
    "素星米": "Vegetable Vermicelli",
    "净面": "Plain Noodles",
    "牛面": "Beef Noodles",
    "鸡面": "Chicken Noodles",
    "叉面": "Char Siu Noodles",
    "鸭面": "Duck Noodles",
    "羊面": "Lamb Noodles",
    "牛米": "Beef Vermicelli",
    "火锅": "Hot Pot",
    "川崎酱": "Kawasaki Sauce",
    "麻辣香锅": "Sichuan Spicy Hot Pot",
    "松鼠鱼": "Squirrel-Shaped Fish",
    "重庆烤鱼": "Chongqing Grilled Fish",
    "锅包肉": "Sweet and Sour Crispy Pork",
    "溜肉段": "Stir-Fried Pork Tenderloin",
    "毛血旺": "Maoxuewang Spicy Hot Pot",
    "夫妻肺片": "Sliced Beef and Ox Offal",
    "三杯鸡": "Three-Cup Chicken",
    "蚂蚁上树": "Ants Climbing a Tree",
    "东北乱炖": "Northeast Mixed Stew",
    "番茄炒鸡蛋": "Stir-Fried Tomato and Egg",
    "炒土豆丝": "Stir-Fried Shredded Potato",
    "酸辣土豆丝": "Hot and Sour Shredded Potato",
    "麻辣香炸炖带鱼": "Spicy Braised and Fried Hairtail",
    "剁椒鱼片": "Fish Slices with Chopped Chili",
    "回锅鱼片": "Twice-Cooked Fish Slices",
    "干煎带鱼": "Pan-Fried Hairtail",
    "豆豉鲮鱼油麦菜": "Cabbage Lettuce with Fermented Black Bean and Dace",
    "麻辣海鲜煲": "Spicy Seafood Pot",
    "香辣大虾": "Spicy King Prawns",
    "椒盐大虾": "Salt and Pepper King Prawns",
    "木须虾仁": "Mu Xu Prawns",
    "椒盐鱿鱼": "Salt and Pepper Squid",
    "咸蛋黄焗大虾": "King Prawns in Salted Egg Yolk",
    "双色冰淇淋": "Two-Flavor Ice Cream",
    "三色冰淇淋": "Three-Flavor Ice Cream",
    "无馅酒酿汤圆": "Glutinous Rice Balls with Fermented Rice",
    "香蕉船": "Banana Boat",
    "炸香蕉": "Fried Banana",
    "炸菠萝": "Fried Pineapple",
    "咸蛋黄南瓜": "Pumpkin with Salted Egg Yolk",
    "粽子": "Rice Dumpling",
    "龙搭汤": "Chicken Dough-Drop Soup",
}

parts = [
    ("免", ""), ("加", ""), ("少", "less "), ("小", "small "),
    ("麻辣", "spicy "), ("椒盐", "salt and pepper "), ("香辣", "spicy "),
    ("蒜蓉", "garlic "), ("蚝油", "oyster sauce "), ("清炒", "stir-fried "),
    ("红烧", "braised "), ("糖醋", "sweet and sour "), ("干锅", "dry pot "),
    ("酱扒", "braised "), ("酸菜", "pickled cabbage "), ("家常", "home-style "),
    ("咖喱", "curry "), ("孜然", "cumin "), ("川味", "Sichuan "),
    ("番茄", "tomato "), ("鸡蛋", "egg "), ("猪肉", "pork "),
    ("牛肉", "beef "), ("羊肉", "lamb "), ("鸡肉", "chicken "),
    ("虾仁", "prawn "), ("大虾", "king prawns "), ("豆腐", "tofu "),
    ("土豆", "potato "), ("土豆片", "potato slices "), ("苦瓜", "bitter melon "),
    ("茄子", "aubergine "), ("菠菜", "spinach "), ("西兰花", "broccoli "),
    ("小白菜", "bok choy "), ("大白菜", "Chinese cabbage "), ("空心菜", "water spinach "),
    ("油麦菜", "cabbage lettuce "), ("黄瓜", "cucumber "), ("海鲜", "seafood "),
    ("排骨", "spare ribs "), ("肥肠", "pork intestine "), ("肝尖", "pork liver "),
    ("猪蹄", "pork trotter "), ("羊蝎子", "lamb spine "),
    ("牛腩", "beef brisket "), ("牛柳", "beef fillet "), ("牛蹄筋", "beef tendon "),
    ("鸭舌", "duck tongue "), ("鱿鱼", "squid "), ("螃蟹", "crab "),
    ("虾", "prawns "), ("蟹", "crab "), ("鱼片", "fish slices "),
    ("鲈鱼", "sea bass "), ("带鱼", "hairtail "), ("鱼", "fish "),
    ("炒饭", "fried rice "), ("炒面", "fried noodles "), ("汤面", "noodle soup "),
    ("汤", "soup "), ("面", "noodles "), ("饭", "rice "), ("饺", "dumplings "),
    ("饺子", "dumplings "), ("汤圆", "glutinous rice balls "), ("粥", "congee "),
    ("冰淇淋", "ice cream "), ("拔丝", "candied "), ("炸", "fried "),
    ("煮", "boiled "), ("蒸", "steamed "), ("炒", "stir-fried "),
    ("肉末", "minced pork "), ("肉丝", "shredded pork "),
    ("四季豆", "green beans "), ("腐竹", "tofu skin "), ("干豆腐", "dried tofu "),
    ("菠菜", "spinach "), ("花生", "peanut "), ("香蕉", "banana "),
    ("菠萝", "pineapple "), ("南瓜", "pumpkin "), ("地瓜", "sweet potato "),
    ("芋头", "taro "), ("玉米", "sweet corn "), ("酪", "pudding "),
]

parts.extend([
    ("麻辣香锅", "Sichuan Spicy Hot Pot"),
    ("松鼠鱼", "Squirrel-Shaped Fish"),
    ("剁椒", "chopped chili "),
    ("回锅", "twice-cooked "),
    ("重庆烤鱼", "Chongqing Grilled Fish"),
    ("干煎", "pan-fried "),
    ("带鱼", "hairtail "),
    ("豆豉", "fermented black bean "),
    ("鲮", "dace "),
    ("風沙", "crispy sand-style "),
    ("风沙", "crispy sand-style "),
    ("锅包肉", "Guobaorou Sweet and Sour Pork"),
    ("溜肉段", "Stir-Fried Pork Tenderloin"),
    ("京酱", "Beijing sauce "),
    ("芫爆", "coriander-fried "),
    ("肚丝", "shredded tripe "),
    ("毛血旺", "Maoxuewang Hot Pot"),
    ("狮子头", "braised pork meatballs "),
    ("猪肉丸", "pork meatballs "),
    ("肉丸", "meatballs "),
    ("猪肉", "pork "),
    ("牛杂", "beef offal "),
    ("羊杂", "lamb offal "),
    ("白肉", "pork belly "),
    ("手撕", "hand-torn "),
    ("五香", "five-spice "),
    ("香波古老肉", "sweet and sour pork "),
    ("古老肉", "sweet and sour pork "),
    ("古老鸡", "sweet and sour chicken "),
    ("塞外小嫩羊", "Inner Mongolia tender lamb "),
    ("金针菇", "enoki mushroom "),
    ("肥牛", "sliced beef "),
    ("肥羊", "sliced lamb "),
    ("小炒", "stir-fried "),
    ("农家", "farmhouse "),
    ("野山椒", "pickled wild chili "),
    ("鸡胗", "chicken gizzard "),
    ("鸡丁", "diced chicken "),
    ("烧汁", "braising sauce "),
    ("三杯", "three-cup "),
    ("四川", "Sichuan "),
    ("三鲜", "three delicacies "),
    ("鲜", "fresh "),
    ("锅贴", "potstickers "),
    ("春卷", "spring rolls "),
    ("虾多士", "shrimp toast "),
    ("烧汁骨", "braised spare ribs "),
    ("干骨", "crispy spare ribs "),
    ("串鸡", "chicken skewers "),
    ("鸭皮", "duck skin "),
    ("古汁", "special dark sauce "),
    ("沙爹", "satay "),
    ("腰果", "cashew "),
    ("双冬", "bamboo shoot and mushroom "),
    ("姜冲", "ginger and scallion "),
    ("什菜", "mixed vegetables "),
    ("香鸭", "fragrant duck "),
    ("蟹黄", "crab roe "),
    ("豆花", "silken tofu pudding "),
    ("羹", "thick soup "),
    ("日式", "Japanese-style "),
    ("一品", "house-special "),
    ("金沙", "golden salted egg yolk "),
    ("咸蛋黄", "salted egg yolk "),
    ("素", "vegetarian "),
    ("星米", "rice vermicelli "),
    ("叉", "char siu "),
    ("毛古", "Mogu-style "),
    ("特咖喱", "special curry "),
    ("净", "plain "),
    ("什才", "mixed seafood "),
    ("双色", "two-color "),
    ("三色", "three-color "),
    ("无馅", "no-filling "),
    ("酒酿", "fermented rice "),
    ("芝麻", "sesame "),
    ("黑芝麻", "black sesame "),
    ("花生", "peanut "),
    ("红豆沙", "red bean paste "),
    ("船", "boat "),
    ("玉米酪", "sweet corn pudding "),
    ("白灼", "blanched "),
    ("腐乳", "fermented bean curd "),
    ("木耳", "wood ear mushroom "),
    ("韭菜", "chives "),
    ("蒜泥", "garlic "),
    ("葱油", "scallion oil "),
    ("葱拌", "scallion salad "),
    ("凉拌", "cold salad "),
    ("风味", "house-style "),
    ("红油", "chili oil "),
    ("炸花生米", "fried peanuts "),
    ("皮蛋", "century egg "),
    ("粉皮", "mung bean sheet jelly "),
    ("猪耳", "pig ear "),
    ("猪头肉", "pork head meat "),
    ("金针菇拌", "enoki mushroom salad "),
    ("海鲜", "seafood "),
    ("香葱", "scallion "),
    ("姜葱", "ginger and scallion "),
    ("木须", "Mu Xu "),
    ("咸蛋黄", "salted egg yolk "),
    ("焗", "baked "),
    ("蟹米", "crab meat "),
    ("鸡面汤", "chicken noodle soup "),
    ("什才豆腐汤", "seafood tofu soup "),
    ("雞", "chicken "),
    ("毛古鸡汤", "Mogu chicken soup "),
    ("萝卜", "radish "),
    ("疙瘩", "dough drop "),
    ("打卤", "noodles with gravy "),
    ("番茄鸡蛋肉", "tomato, egg and pork "),
    ("白蘸", "plain blanched "),
    ("蛋饼", "egg pancake "),
    ("酱油", "soy sauce "),
    ("烧鸭", "roast duck "),
    ("牛腩汤面", "beef brisket noodle soup "),
    ("番茄鸡蛋疙瘩汤", "tomato egg dough-drop soup "),
    ("肉卤", "pork gravy "),
    ("赠送", "complimentary "),
    ("豆皮", "tofu skin "),
    ("排骨面", "pork rib noodles "),
    ("12个", "12 pieces "),
    ("云吞汤", "wonton soup "),
    ("瘦肉粥", "lean pork congee "),
    ("雪菜", "pickled mustard greens "),
    ("什菜汤面", "mixed vegetable noodle soup "),
    ("乌冬", "udon "),
    ("铁板", "sizzling plate "),
    ("蛋饭", "egg rice "),
])


def translate(name):
    name = name.strip()
    if name in dict_exact:
        return dict_exact[name]
    cleaned = name
    cleaned = re.sub(r"[（(].*?[）)]", "", cleaned)
    cleaned = re.sub(r"（免肉）|免肉", "", cleaned)
    cleaned = re.sub(r"[（]赠送[）]|\（赠送\）", "", cleaned)
    cleaned = re.sub(r"\b(?:lychee|broccoli|hampagne|champagne)\b", "", cleaned, flags=re.I)
    result = cleaned
    for zh, en in parts:
        result = result.replace(zh, en)
    result = re.sub(r"\s+", " ", result).strip(" -")
    if not result:
        return name
    return result[0].upper() + result[1:]


def code_from(text):
    match = re.search(r"[（(]([^（）)]+)[）)]", text)
    return match.group(1).strip() if match else ""


def clean_name(text):
    text = text.strip().strip("- ")
    text = re.sub(r"^\d+\)\s*", "", text)
    text = re.sub(r"^\([^)]*\)\s*", "", text)
    return text


items = {}
category_order = []


def add_item(category, name, code):
    category = category.strip()
    name = clean_name(name)
    if not category or not name:
        return
    if category in {"MAIN MENU BUTTONS / CATEGORIES (Bottom Grid)", "SYSTEM / UI BUTTONS"}:
        return
    if name.lower() in {"restaurant", "takeaway", "drink", "manager", "layout", "check bill", "accept", "open drawer", "英语", "查看", "餐码", "数", "large", "small", "change price", "clear", "one", "one", "go", "total"}:
        return
    if not re.search(r"[A-Za-z\u3400-\u9fff]", name):
        return
    key = f"{category}|{name}|{code}"
    if key in items:
        return
    items[key] = {
        "Code": code,
        "NameEn": translate(name),
        "NameZh": name,
        "Category": category,
        "Price": 0,
    }
    if category not in category_order:
        category_order.append(category)


for file in files:
    text = file.read_text(encoding="utf-8")
    category = ""
    for line in text.splitlines():
        line = line.strip()
        if not line:
            continue

        heading = re.match(r"^=== CATEGORY:\s*(.*?)\s*===$", line)
        if heading:
            raw = heading.group(1)
            category = raw.split("/", 1)[0].strip()
            category = re.sub(r"\s*\([^)]*\)\s*$", "", category).strip()
            category_order.append(category) if category not in category_order else None
            continue

        bracket = re.match(r"^\[([^\]]+)\]", line)
        if bracket:
            raw = bracket.group(1)
            category = raw.split("-", 1)[0].split("/", 1)[0].strip()
            category_order.append(category) if category not in category_order else None
            continue

        number_heading = re.match(r"^[一二三四五六七八九十]+[、.]\s*(.+)$", line)
        if number_heading:
            category = re.split(r"\s*/\s*|（", number_heading.group(1))[0].strip()
            if category in {"午餐套餐", "套 餐"}:
                category = "午餐套餐"
            category_order.append(category) if category not in category_order else None
            continue

        main_button = re.match(r"^=== (MAIN MENU|SYSTEM)", line)
        if main_button:
            category = "MAIN MENU BUTTONS / CATEGORIES (Bottom Grid)"
            continue

        item_line = re.sub(r"^-\s*", "", line)
        if item_line == line and not line.startswith(("说明", "-", "保留", "个别", "同一", "分类按钮")):
            pass

        if category and ("|" not in item_line):
            if item_line.startswith("+"):
                add_item(category, item_line, "")
                continue
            matches = list(re.finditer(r"(?:^|(?<=\s))(.+?)[（(]([^（）)]+)[）)]", item_line))
            if matches:
                if len(matches) == 1:
                    full = matches[0].group(0).strip()
                    name = matches[0].group(1).strip()
                    code = matches[0].group(2).strip()
                    if " - " in name:
                        name = name.split(" - ", 1)[0].strip()
                    add_item(category, name, code)
                else:
                    for match in matches:
                        add_item(category, match.group(1).strip(), match.group(2).strip())
                continue
            if "-" in item_line and not item_line.startswith("中午套餐"):
                left = item_line.split("-", 1)[0].strip()
                add_item(category, left, "")
                continue
            if " " in item_line:
                pieces = re.split(r"\s+", item_line)
                if len(pieces) == 1:
                    add_item(category, pieces[0], "")
            else:
                add_item(category, item_line, "")

output_items = list(items.values())
for item in output_items:
    item["NameZh"] = re.sub(r"\s*[\x00-\x1f]+\s*", " ", item["NameZh"]).strip()

menu = {
    "Categories": category_order,
    "Items": output_items,
}

destination = root / "dist-native" / "menu.json"
destination.write_text(json.dumps(menu, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({"categories": len(category_order), "items": len(output_items)}, ensure_ascii=False))
