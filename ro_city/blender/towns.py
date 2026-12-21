"""Which models, pictures and ground rules belong to which town."""
import importlib
import os
import pathlib
import pkgutil


def load(name):
    """The town's (models, plants, symmetric names). Payon's modules lie beside this file, other towns have a folder.

    RO_TOWN_MODULES=houses,shops loads only those modules, to work on one while others are unfinished.
    """
    if name == "payon":
        import buildings
        import plants
        import props  # noqa: F401  (adds its models to buildings.MODELS)
        return buildings.MODELS, plants.MODELS, {"궁1", "대문", "팔각정", "폐이욘_건물1", "폐이욘_건물3", "다리", "다리2", "다리3"}
    town = importlib.import_module(name)
    only = [m for m in os.environ.get("RO_TOWN_MODULES", "").split(",") if m]
    for module in pkgutil.iter_modules([str(pathlib.Path(__file__).parent / name)]):
        if not module.name.startswith("_") and (not only or module.name in only):
            importlib.import_module(f"{name}.{module.name}")
    return town.MODELS, town.PLANTS, town.SYMMETRIC


def of_file(path):
    """"prontera" for .../prontera_original.glb."""
    return pathlib.Path(path).stem.removesuffix("_original")
