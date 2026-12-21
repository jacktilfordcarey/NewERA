import json
import re
from pathlib import Path

root = Path(__file__).resolve().parent
menu_file = root / "dist-native" / "menu.json"

raw_lines = r"""
肉末豆腐饭 L18b
红烧豆腐饭 L18A
土豆烧牛腩饭 L1
蟹肉西兰花饭 L16A
溜肉段饭 L24
古老鸡饭 L2
宫保鸡丁饭 L3
古老肉饭 L4
木须肉饭 L5
回锅肉饭 L6
鱼香肉丝饭 L7
红烧肉土豆饭 L8
干煸四季豆饭 L9
酸菜肉丝饭 L10
麻婆豆腐饭 L11
地三鲜饭 L12
鱼香茄子饭 L13
烧茄子饭 L14
酸辣土豆丝饭 L15
蒜蓉西兰花饭 L16
番茄鸡蛋饭 L17
家常豆腐饭 L18
黑椒牛肉饭 L19
黑椒鸡肉饭 L20
咖喱鸡饭 L22
什菜豆腐(炸)饭 L21
咖喱牛饭 L23
扬州炒面 L30
鸡肉炒面 L31
星洲炒米粉 L32
扬州炒饭 L33
古下饭 l34
毛古鸡饭 le01
蚂蚁上树饭 L26
蚝油鸡饭 ls01
蒜薹炒肉饭 L25
排骨烧土豆饭 L27
川味豆腐牛腩饭 L1A
烧鸭饭 ll001
回锅鱼片饭 L6A
韭菜炒蛋饭 L28
酱扒茄条饭 L29
""".strip().splitlines()

english = {
    "肉末豆腐饭": "Minced Pork Tofu Rice",
    "红烧豆腐饭": "Braised Tofu Rice",
    "土豆烧牛腩饭": "Braised Beef Brisket with Potato Rice",
    "蟹肉西兰花饭": "Crab Meat Broccoli Rice",
    "溜肉段饭": "Sweet and Sour Pork Tenderloin Rice",
    "古老鸡饭": "Sweet and Sour Chicken Rice",
    "宫保鸡丁饭": "Kung Pao Chicken Rice",
    "古老肉饭": "Sweet and Sour Pork Rice",
    "木须肉饭": "Mu Xu Pork Rice",
    "回锅肉饭": "Twice-Cooked Pork Rice",
    "鱼香肉丝饭": "Yu Xiang Shredded Pork Rice",
    "红烧肉土豆饭": "Braised Pork and Potato Rice",
    "干煸四季豆饭": "Dry-Fried Green Beans Rice",
    "酸菜肉丝饭": "Pickled Cabbage with Pork Rice",
    "麻婆豆腐饭": "Mapo Tofu Rice",
    "地三鲜饭": "Three Fresh Vegetables Rice",
    "鱼香茄子饭": "Yu Xiang Aubergine Rice",
    "烧茄子饭": "Braised Aubergine Rice",
    "酸辣土豆丝饭": "Hot and Sour Potato Rice",
    "蒜蓉西兰花饭": "Garlic Broccoli Rice",
    "番茄鸡蛋饭": "Tomato and Egg Rice",
    "家常豆腐饭": "Home-Style Tofu Rice",
    "黑椒牛肉饭": "Black Pepper Beef Rice",
    "黑椒鸡肉饭": "Black Pepper Chicken Rice",
    "咖喱鸡饭": "Chicken Curry Rice",
    "什菜豆腐(炸)饭": "Fried Mixed Vegetable Tofu Rice",
    "咖喱牛饭": "Beef Curry Rice",
    "扬州炒面": "Yangzhou Fried Noodles",
    "鸡肉炒面": "Chicken Fried Noodles",
    "星洲炒米粉": "Singapore-Style Fried Rice Vermicelli",
    "扬州炒饭": "Yangzhou Fried Rice",
    "古下饭": "Gu Xia Rice",
    "毛古鸡饭": "Mogu Chicken Rice",
    "蚂蚁上树饭": "Ants Climbing a Tree Rice",
    "蚝油鸡饭": "Chicken with Oyster Sauce Rice",
    "蒜薹炒肉饭": "Garlic Chive Pork Rice",
    "排骨烧土豆饭": "Spare Ribs with Potato Rice",
    "川味豆腐牛腩饭": "Sichuan Tofu and Beef Brisket Rice",
    "烧鸭饭": "Roast Duck Rice",
    "回锅鱼片饭": "Twice-Cooked Fish Rice",
    "韭菜炒蛋饭": "Chive and Egg Rice",
    "酱扒茄条饭": "Braised Aubergine Rice",
}

menu = json.loads(menu_file.read_text(encoding="utf-8"))
category = "午餐套餐"
if category not in menu["Categories"]:
    menu["Categories"].insert(0, category)

existing = {
    (item["NameZh"], item["Code"].lower())
    for item in menu["Items"]
    if item.get("Category") == category
}

added = 0
for raw in raw_lines:
    parts = raw.rsplit(" ", 1)
    if len(parts) != 2:
        continue
    name, code = parts
    code = code.strip()
    key = (name.strip(), code.lower())
    if key in existing:
        continue
    menu["Items"].append({
        "Code": code,
        "NameZh": name.strip(),
        "NameEn": english[name.strip()],
        "Category": category,
        "Price": 0,
    })
    existing.add(key)
    added += 1

menu_file.write_text(json.dumps(menu, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({"added": added, "category": category}))
