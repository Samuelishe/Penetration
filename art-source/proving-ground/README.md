# Сельское окружение полигона

Оригинальный набор Penetration! для сельской местности начала XX века. Геометрия создана в Blender через `bpy` из примитивов и собственных мешей. Третьесторонних моделей, текстур и материалов в наборе нет. Исходник `countryside.blend` раскладывает образцы по сетке для обзора. Игровые FBX экспортируются с локальным началом координат, до раскладки.

- Три дерева, два кустарника, два пучка травы, три камня, два типа изгороди, ворота и сарай.
- Доски, стойки и секции крыши сохраняют собственные меши и пивоты. Unity назначает упрощённые коллайдеры, массы, пороги удара и материалы при сборке префабов.
- Игровые меши лежат в `Assets/Penetration/Art/Countryside/Models/`, префабы — в `Assets/Penetration/Prefabs/Environment/`. Размеры в метрах. `.blend` и `.fbx` хранятся в Git LFS.

Запусти Blender 5.2.5 LTS из корня репозитория.

```powershell
& $blender --background --factory-startup --threads 2 --python-exit-code 1 --python art-source/proving-ground/model.py
```

При необходимости повторно собрать префабы и заселение сцены через **Penetration → Authoring → Regenerate Proving Ground Countryside**. Команда сохраняет ProvingGround, поэтому её стоит запускать с закрытыми изменениями сцены. В CI или локально возможен `-executeMethod Penetration.EditorTools.CountrysideAuthoring.Run`. Учебные участки и принятый Renault FT сохраняются.
