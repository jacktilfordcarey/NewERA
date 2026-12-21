import json
import re
from pathlib import Path

root = Path(__file__).resolve()
drinks_file = root.parent / "drinks.txt"
menu_file = root.parent / "dist-native" / "menu.json"

category_names = {
    "BOTTLED BEER": "瓶装啤酒",
    "CHAMPAGNE/SPARKLING": "香槟/气泡酒",
    "RED WINES": "红葡萄酒",
    "ROSE WINES": "桃红葡萄酒",
    "SOFT DRINKS": "软饮料",
    "SPIRITS": "烈酒",
    "TEA/COFFEE": "茶/咖啡",
    "WHITE WINES": "白葡萄酒",
    "OPTIONS": "调饮",
}

translations = {
    "qindao": "Tsingtao",
    "snow": "Snow Beer",
    "long bloned": "Long Blond",
    "Tiger": "Tiger Beer",
    "Cider Bulmers": "Bulmers Cider",
    "Adnams - The bitter": "Adnams Bitter",
    "Becks": "Becks",
    "Tsingtao": "Tsingtao",
    "Prosecco": "Prosecco",
    "Champagne": "Champagne",
    "Cava": "Cava",
    "Still Mineral Water (大)": "Large Still Mineral Water",
    "Still Mineral Water (小)": "Small Still Mineral Water",
    "plum drink酸梅": "Sour Plum Drink",
    "diet coke": "Diet Coke",
    "coke": "Coca-Cola",
    "Soy Milk (HOT/COLD)": "Soy Milk (Hot/Cold)",
    "Lemon Tea": "Lemon Tea",
    "Herber Tea": "Herbal Tea",
    "tango": "Tango",
    "Parkling Mineral Water (小)": "Small Sparkling Mineral Water",
    "Parkling Mineral Water (大)": "Large Sparkling Mineral Water",
    "iced green tea": "Iced Green Tea",
    "Aloe Vera": "Aloe Vera Drink",
    "Lipton Ice Tea": "Lipton Iced Tea",
    "Mango Juice": "Mango Juice",
    "Apple Juice": "Apple Juice",
    "椰汁、": "Coconut Juice",
    "盒菊花": "Chrysanthemum Drink",
    "noodle": "Noodle",
    "小名溜溜": "Xiaoming Lychee",
    "元森白桃": "Genmori White Peach",
    "东方树叶": "Oriental Leaf Tea",
    "large iced tea": "Large Iced Tea",
    "large 7 up": "Large 7 Up",
    "big soy milk": "Large Soy Milk",
    "7up": "7 Up",
    "小名绿茶": "Xiaoming Green Tea",
    "山楂": "Hawthorn Drink",
    "小名红茶": "Xiaoming Black Tea",
    "茶n茉莉": "Jasmine Tea",
    "茶n蜜桃": "Peach Tea",
    "加多宝": "JDB Herbal Tea",
    "orange juice": "Orange Juice",
    "large aloe vera": "Large Aloe Vera Drink",
    "iced black tea": "Iced Black Tea",
    "波子汽水": "Ramune Soda",
    "jinro韩国": "Jinro Korean Soju",
    "开瓶费": "Bottle Opening Fee",
    "Port": "Port",
    "Brandy": "Brandy",
    "Rum": "Rum",
    "Gine": "Gin",
    "Vodka": "Vodka",
    "Dack Daniels": "Jack Daniel's",
    "James Irish Whisky": "Jameson Irish Whisky",
    "Whisky": "Whisky",
    "Sake (1/2 Btl)": "Sake (Half Bottle)",
    "Sake (1/4 Btl)": "Sake (Quarter Bottle)",
    "fe汾酒": "Fenjiu",
    "蛋糕": "Cake",
    "meal": "Meal",
    "Chrysanthemum Tea": "Chrysanthemum Tea",
    "Oolong Tea": "Oolong Tea",
    "Po Nee Tea": "Pu-erh Tea",
    "Jasmine Tea": "Jasmine Tea",
    "Hot Chocolate": "Hot Chocolate",
    "Filter Coffee": "Filter Coffee",
    "Green Tea": "Green Tea",
    "English Tea": "English Tea",
    "Slim Lime Tonic": "Slim Lime Tonic",
    "Tonic Water": "Tonic Water",
    "Ginger Ale": "Ginger Ale",
    "Lemonade": "Lemonade",
    "Diet Coke": "Diet Coke",
    "Coke": "Coca-Cola",
}


def parse_code_and_name(line):
    match = re.match(r"^\(([^)]+)\)\s*(.*)$", line)
    if match:
        return match.group(1).strip(), match.group(2).strip()
    return "", line.strip()


menu = json.loads(menu_file.read_text(encoding="utf-8"))
drink_categories = list(category_names.values())

for category in drink_categories:
    if category not in menu["Categories"]:
        menu["Categories"].append(category)

menu["Items"] = [
    item for item in menu["Items"]
    if item.get("Category") not in drink_categories
]

category = None
item_count = 0
for raw_line in drinks_file.read_text(encoding="utf-8").splitlines():
    line = raw_line.strip()
    if not line:
        continue
    heading = re.fullmatch(r"===\s*(.+?)\s*===", line)
    if heading:
        category = category_names.get(heading.group(1).strip())
        continue
    if line == "UNOPENED CATEGORY TABS (Visible on bottom menu)":
        category = None
        continue
    if category is None:
        continue

    code, name = parse_code_and_name(line)
    if not name:
        continue
    name_en = translations.get(name, name)
    menu["Items"].append({
        "Code": code,
        "NameZh": name,
        "NameEn": name_en,
        "Category": category,
        "Price": 0,
    })
    item_count += 1

menu_file.write_text(
    json.dumps(menu, ensure_ascii=False, indent=2),
    encoding="utf-8",
)
print(json.dumps({"drink_categories": len(drink_categories), "drink_items": item_count}, ensure_ascii=False))
