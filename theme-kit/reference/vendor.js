// Optional example library. This file runs in the theme, with exactly the same
// permissions as a theme that uses only window.hub. It has no host-side imports.
const Kit = (()=>{
'use strict'
const icons = {
  search: 'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0M15 15l6 6',
  palette: 'M12 3a9 9 0 0 0 0 18c3 0 1-4 4-4h1a5 5 0 0 0 5-5c0-5-5-9-10-9M7 12v.5M10 8v.5M15 8v.5M18 12v.5',
  layout: 'M3 4h18v16H3zM10 4v16',
  spark: 'M10 3Q10 12 2 12 10 12 10 21 10 12 18 12 10 12 10 3M19 2v6M16 5h6',
  code: 'M7 7l-5 5 5 5m10-10 5 5-5 5M14 3l-4 18',
  power: 'M12 2v10M7 5a9 9 0 1 0 10 0',
  home: 'M3 10 12 3l9 7v11h-7v-7h-4v7H3Z',
  worlds: 'M3 4h7v7H3zM14 4h7v7h-7zM3 15h7v6H3zM14 15h7v6h-7z',
  mods: 'M12 2 2 7l10 5 10-5zM2 12l10 5 10-5M2 17l10 5 10-5',
  saves: 'M3 4h18v5H3zM5 9v12h14V9M10 13h4',
  library: 'M3 4v16M8 4v16M13 4v16M17 5l4 14',
  history: 'M4 12a8 8 0 1 0 2-5L3 10m0-6v6h6m3-3v5l3 2',
  download: 'M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5',
  prefs:
    'M10 2h4l.7 3 2 .9 3-1 2 3.4-2.3 2V14l2.3 2-2 3.2-3-.9-2 .9L14 22h-4l-.7-2.8-2-.9-3 .9-2-3.2 2.3-2v-3.7l-2.3-2 2-3.4 3 1 2-.9zM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0',
  plus: 'M5 12h14M12 5v14',
  arrow: 'M5 12h14m-6-6 6 6-6 6',
  play: 'M6 4 20 12 6 20Z',
  close: 'M6 6l12 12M6 18 18 6',
  back: 'M5 12h14m-8-6-6 6 6 6',
  folder: 'M3 6h7l2 3h9v11H3ZM4 13h16',
  check: 'M4 13l5 5L20 6',
  refresh: 'M4 11a8 8 0 0 1 14-5l2 3M20 4v5h-5M20 13a8 8 0 0 1-14 5l-2-3M4 20v-5h5',
  more: 'M5 12h.5M12 12h.5M19 12h.5',
  pin: 'm6 4 13 0-3 4v5l3 3H5l3-3V8ZM12 16v6',
  copy: 'M9 8h12v13H9zM15 5V3H3v13h3',
  export: 'M12 3v12M7 8l5-5 5 5M4 14v7h16v-7',
  external: 'M10 4H4v16h16v-6M12 12l8-8M14 4h6v6',
  server: 'M3 4h18v6H3zM3 14h18v6H3zM6 7h2M6 17h2',
  disk: 'M3 13l3-9h12l3 9v7H3zM3 13h18M16 16h2',
  info: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18ZM12 11v5M12 7v.5',

  sky:'M3 17a4 4 0 0 1 2-7 7 7 0 0 1 14 1 3 3 0 0 1 0 6H3Z',
  sun:'M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1 1m12 12 1 1M5 19l1-1M18 6l1-1M17 12a5 5 0 1 1-10 0 5 5 0 1 1 10 0',
  moon:'M21 14A9 9 0 1 1 10 3a8 8 0 0 0 11 11Z',
  command:'M8 8V5a3 3 0 1 0-3 3h14a3 3 0 1 0-3-3v14a3 3 0 1 0 3-3H5a3 3 0 1 0 3 3Z',
  sort:'M5 6h14M5 12h10M5 18h5',
  bookmark:'M6 3h12v18l-6-5-6 5Z',
  chart:'M3 19V5m0 14h18M8 14v-3m5 3V7m5 7V4',
  swap:'M3 7h17l-4-4m5 14H4l4 4',
  minus:'M5 12h14',
  right:'M9 5l7 7-7 7',
  left:'M15 5l-7 7 7 7',

  compass:'M12 3a9 9 0 1 0 .01 0zm4 5-2 6-6 2 2-6z',
  fish:'M3 12c3-5 9-8 15-2l3-3v10l-3-3c-6 6-12 3-15-2ZM8 11h.1m4-4-1-3M12 17l-1 3',
  globe:'M21 12a9 9 0 1 0-18 0 9 9 0 1 0 18 0ZM3 12h18M12 3q-8 9 0 18 8-9 0-18Z',
  wave:'M3 10q4-3 9 0t9 0M3 15q4-3 9 0t9 0',
  flag:'M5 22V3q3-2 7 0t8 0v10q-4 2-8 0t-7 0',
}
const dictionary={
"已下架":{"en":"Archived","fr":"Retirée","ru":"Снята с публикации","pt":"Arquivado"},
"预览版":{"en":"Preview","fr":"Préversion","ru":"Предварительная","pt":"Prévia"},
"正式版":{"en":"Stable","fr":"Stable","ru":"Стабильная","pt":"Estável"},
"源码":{"en":"Source","fr":"Sources","ru":"Исходники","pt":"Código-fonte"},
"双端增强版本":{"en":"Client and server","fr":"Client et serveur","ru":"Клиент и сервер","pt":"Cliente e servidor"},
"统一版本":{"en":"Use one version","fr":"Version commune","ru":"Одна версия","pt":"Usar uma versão"},
"分别选择":{"en":"Choose separately","fr":"Choisir séparément","ru":"Выбрать отдельно","pt":"Escolher separadamente"},
"安装客户端":{"en":"Install client","fr":"Installer le client","ru":"Установить клиент","pt":"Instalar cliente"},
"构建客户端":{"en":"Build client","fr":"Compiler le client","ru":"Собрать клиент","pt":"Compilar cliente"},
"构建服务端":{"en":"Build server","fr":"Compiler le serveur","ru":"Собрать сервер","pt":"Compilar servidor"},
"补丁":{"en":"Patch","fr":"Correctif","ru":"Патч","pt":"Patch"},
"前置 MOD":{"en":"Dependency","fr":"Dépendance","ru":"Зависимость","pt":"Dependência"},
"排序参考":{"en":"Load after","fr":"Charger après","ru":"Загружать после","pt":"Carregar depois de"},
"预览会缓存所选 MOD，读取清单后再确认安装。":{"en":"Preview caches the selected MODs and checks their manifests before you confirm installation.","fr":"L’aperçu met les MOD en cache et vérifie leurs manifestes avant la confirmation.","ru":"При проверке Hub кеширует выбранные моды и читает манифесты до подтверждения установки.","pt":"A prévia guarda os MODs selecionados em cache e confere os manifestos antes de você confirmar a instalação."},
"待核对 MOD":{"en":"Review MODs","fr":"MOD à vérifier","ru":"Проверить моды","pt":"Revisar MODs"},
"核对后台 MOD":{"en":"Compare server MODs","fr":"Comparer les MOD du serveur","ru":"Сверить моды сервера","pt":"Comparar MODs do servidor"},
"最新兼容版本":{"en":"Latest compatible","fr":"Dernière compatible","ru":"Последняя совместимая","pt":"Mais recente compatível"},
"客户端增强版本":{"en":"Client revision","fr":"Révision du client","ru":"Сборка клиента","pt":"Revisão do cliente"},
"服务端增强版本":{"en":"Server revision","fr":"Révision du serveur","ru":"Сборка сервера","pt":"Revisão do servidor"},
"检查增强版本":{"en":"Check revisions","fr":"Vérifier les révisions","ru":"Проверить сборки","pt":"Verificar revisões"},
"增强版本":{"en":"MOD builds","fr":"Versions MOD","ru":"Сборки MOD","pt":"Compilações de MOD"},
"已构建":{"en":"Built","fr":"Compilé","ru":"Собрано","pt":"Compilado"},
  "首页":{"en":"Home","fr":"Accueil","ru":"Главная","pt":"Início"},
  "我的环境":{"en":"Environments","fr":"Environnements","ru":"Мои среды","pt":"Ambientes"},
  "环境详情":{"en":"Environment details","fr":"Détails","ru":"Сведения о среде","pt":"Detalhes do ambiente"},
  "概览":{"en":"Overview","fr":"Aperçu","ru":"Обзор","pt":"Visão geral"},
  "环境配置":{"en":"Environment settings","fr":"Configurer","ru":"Настройки среды","pt":"Configurações do ambiente"},
  "历史与诊断":{"en":"History & diagnostics","fr":"Historique et diagnostic","ru":"История и диагностика","pt":"Histórico e diagnóstico"},
  "新建环境":{"en":"New environment","fr":"Nouvel environnement","ru":"Новая среда","pt":"Novo ambiente"},
  "选择 MOD":{"en":"Select mods","fr":"Choisir les mods","ru":"Выбрать моды","pt":"Selecionar mods"},
  "确认变更":{"en":"Review changes","fr":"Confirmer les changements","ru":"Подтверждение изменений","pt":"Revisar alterações"},
  "MOD 详情":{"en":"Mod details","fr":"Détails du mod","ru":"Сведения о моде","pt":"Detalhes do mod"},
  "MOD 中心":{"en":"Mod Center","fr":"Centre de mods","ru":"Центр модов","pt":"Central de mods"},
  "资料库":{"en":"Library","fr":"Bibliothèque","ru":"Библиотека","pt":"Biblioteca"},
  "本地服务":{"en":"Local server","fr":"Serveur local","ru":"Локальный сервер","pt":"Servidor local"},
  "运行组件":{"en":"Components","fr":"Composants","ru":"Компоненты","pt":"Componentes"},
  "外部目录":{"en":"External folders","fr":"Dossiers externes","ru":"Внешние папки","pt":"Pastas externas"},
  "存储空间":{"en":"Storage","fr":"Stockage","ru":"Хранилище","pt":"Armazenamento"},
  "存档与备份":{"en":"Saves & backups","fr":"Sauvegardes","ru":"Сохранения и копии","pt":"Saves e backups"},
  "全部备份":{"en":"All backups","fr":"Toutes les copies","ru":"Все копии","pt":"Todos os backups"},
  "存档迁移":{"en":"Save transfer","fr":"Transfert de sauvegarde","ru":"Перенос сохранений","pt":"Transferência de save"},
  "任务与记录":{"en":"Activity","fr":"Activité","ru":"Задачи и журнал","pt":"Atividade"},
  "设置":{"en":"Settings","fr":"Réglages","ru":"Настройки","pt":"Configurações"},
  "存储与备份":{"en":"Storage & backups","fr":"Stockage et copies","ru":"Хранилище и копии","pt":"Armazenamento e backups"},
  "自由主题":{"en":"Custom layouts","fr":"Thèmes libres","ru":"Авторские темы","pt":"Layouts personalizados"},
  "帮助与关于":{"en":"About & help","fr":"Aide et à propos","ru":"Справка","pt":"Sobre e ajuda"},
  "启动游戏":{"en":"Play","fr":"Jouer","ru":"Играть","pt":"Jogar"},
  "继续游戏":{"en":"Continue","fr":"Continuer","ru":"Продолжить","pt":"Continuar"},
  "启动服务":{"en":"Start services","fr":"Démarrer les services","ru":"Запустить службы","pt":"Iniciar serviços"},
  "查看状态":{"en":"Status","fr":"État","ru":"Статус","pt":"Ver status"},
  "打开登录器":{"en":"Open launcher","fr":"Ouvrir le lanceur","ru":"Открыть лаунчер","pt":"Abrir inicializador"},
  "返回游戏":{"en":"Return to game","fr":"Reprendre","ru":"К игре","pt":"Voltar ao jogo"},
  "返回登录器":{"en":"Return to launcher","fr":"Retour au lanceur","ru":"К лаунчеру","pt":"Voltar ao inicializador"},
  "创建副本":{"en":"Create copy","fr":"Créer une copie","ru":"Создать копию","pt":"Criar cópia"},
  "添加游戏文件":{"en":"Add game files","fr":"Ajouter les fichiers","ru":"Добавить файлы игры","pt":"Adicionar arquivos do jogo"},
  "检查游戏文件":{"en":"Check game files","fr":"Vérifier les fichiers de jeu","ru":"Проверьте игровые файлы","native":true,"pt":"Verificar arquivos do jogo"},
  "查看启动条件":{"en":"Launch requirements","fr":"Prérequis","ru":"Условия запуска","pt":"Requisitos para iniciar"},
  "取消归档":{"en":"Unarchive","fr":"Désarchiver","ru":"Извлечь из архива","pt":"Desarquivar"},
  "可以启动":{"en":"Ready","fr":"Prêt","ru":"Готово","pt":"Pronto"},
  "游戏运行中":{"en":"Game running","fr":"En jeu","ru":"В игре","pt":"Jogo em execução"},
  "已归档":{"en":"Archived","fr":"Archivé","ru":"В архиве","pt":"Arquivado"},
  "服务已就绪":{"en":"Services ready","fr":"Services prêts","ru":"Службы готовы","pt":"Serviços prontos"},
  "游戏启动中":{"en":"Launching game","fr":"Lancement","ru":"Запуск игры","pt":"Iniciando o jogo"},
  "等待登录":{"en":"Waiting for login","fr":"Connexion en attente","ru":"Ожидание входа","pt":"Aguardando login"},
  "等待服务就绪":{"en":"Starting services","fr":"Démarrage des services","ru":"Запуск служб","pt":"Iniciando serviços"},
  "部分服务运行中":{"en":"Some services running","fr":"Services partiels","ru":"Частичный запуск","pt":"Alguns serviços em execução"},
  "仅供复用":{"en":"Reuse only","fr":"Réutilisation seule","ru":"Только ресурсы","pt":"Só para reutilizar"},
  "需要检查":{"en":"Check required","fr":"À vérifier","ru":"Нужна проверка","pt":"Verificação necessária"},
  "等待切换":{"en":"Switch pending","fr":"En attente","ru":"Ожидание","pt":"Troca pendente"},
  "创建备份":{"en":"Create backup","fr":"Créer une copie","ru":"Создать копию","pt":"Criar backup"},
  "应用配置":{"en":"Apply setup","fr":"Appliquer","ru":"Применить","pt":"Aplicar configuração"},
  "刷新名录":{"en":"Refresh catalog","fr":"Actualiser","ru":"Обновить каталог","pt":"Atualizar catálogo"},
  "关闭环境":{"en":"Stop environment","fr":"Arrêter","ru":"Остановить среду","native":true,"pt":"Parar ambiente"},
  "检查环境":{"en":"Check environment","fr":"Vérifier","ru":"Проверить среду","pt":"Verificar ambiente"},
  "下载":{"en":"Download","fr":"Télécharger","ru":"Скачать","pt":"Baixar"},
  "校验备份":{"en":"Verify backup","fr":"Vérifier la sauvegarde","ru":"Проверить резервную копию","native":true,"pt":"Verificar backup"},
  "恢复备份":{"en":"Restore backup","fr":"Restaurer","ru":"Восстановить","pt":"Restaurar backup"},
  "导入":{"en":"Import","fr":"Importer","ru":"Импорт","pt":"Importar"},
  "准备运行组件":{"en":"Prepare components","fr":"Préparer les composants","ru":"Подготовить компоненты","pt":"Preparar componentes"},
  "添加 MOD":{"en":"Add mods","fr":"Ajouter des mods","ru":"Добавить моды","pt":"Adicionar mods"},
  "移除环境":{"en":"Remove environment","fr":"Supprimer l' environnement","ru":"Удалить среду","native":true,"pt":"Remover ambiente"},
  "下载 MOD":{"en":"Download mod","fr":"Télécharger mod","ru":"Скачать mod","native":true,"pt":"Baixar mod"},
  "尚未启动":{"en":"Never started","fr":"Jamais commencé","ru":"Никогда не начиналось","pt":"Nunca iniciado"},
  "双端增强":{"en":"Client + server mods","fr":"MOD des deux côtés","ru":"Моды с обеих сторон","pt":"MODs de cliente + servidor"},
  "客户端增强":{"en":"Client mods","fr":"MOD client","ru":"Моды клиента","pt":"MODs de cliente"},
  "服务端增强":{"en":"Server mods","fr":"MOD serveur","ru":"Моды сервера","pt":"MODs de servidor"},
  "纯净版":{"en":"Vanilla","fr":"Standard","ru":"Без модов","native":true,"pt":"Original"},
  "本地单机":{"en":"Local","fr":"Local","ru":"Локально","pt":"Local"},
  "双端":{"en":"Both","fr":"Les deux","ru":"Обе стороны","pt":"Ambos"},
  "服务端":{"en":"Server","fr":"Serveur","ru":"Сервер","native":true,"pt":"Servidor"},
  "客户端":{"en":"Client","fr":"Client","ru":"Клиент","pt":"Cliente"},
  "在 Hub 中打开":{"en":"Open in Hub","fr":"Ouvrir dans Hub","ru":"Открыть в Hub","pt":"Abrir no Hub"},
  "上一个环境":{"en":"Previous environment","fr":"Environnement précédent","ru":"Предыдущая среда","pt":"Ambiente anterior"},
  "下一个环境":{"en":"Next environment","fr":"Suivant","ru":"Следующая среда","pt":"Próximo ambiente"},
  "主菜单":{"en":"Main menu","fr":"Menu principal","ru":"Главное меню","pt":"Menu principal"},
  "本地储备":{"en":"Local library","fr":"Réserve locale","ru":"Локальные","pt":"Biblioteca local"},
  "独立存档":{"en":"Separate save","fr":"Sauvegarde séparée","ru":"Отдельное сохранение","pt":"Save separado"},
  "备份":{"en":"Backup","fr":"Copie de sécurité","ru":"Резервная копия","pt":"Backup"},
  "环境":{"en":"Environment","fr":"Environnement","ru":"Среда","pt":"Ambiente"},
  "操作记录":{"en":"Activity","fr":"Activité","ru":"Действие","pt":"Atividade"},
  "最近动态":{"en":"Recent activity","fr":"Activité récente","ru":"Недавние действия","pt":"Atividade recente"},
  "全部记录":{"en":"All activity","fr":"Tout voir","ru":"Все записи","pt":"Toda a atividade"},
  "暂无记录":{"en":"No history","fr":"Aucun historique","ru":"Нет записей","pt":"Sem histórico"},
  "可用空间":{"en":"Free space","fr":"Espace libre","ru":"Свободно","pt":"Espaço livre"},
  "我的湖畔":{"en":"My lake","fr":"Mon lac","ru":"Моё озеро","pt":"Meu lago"},
  "游戏文件":{"en":"Game files","fr":"Fichiers du jeu","ru":"Файлы игры","pt":"Arquivos do jogo"},
  "偏好设置":{"en":"Preferences","fr":"Préférences","ru":"Параметры","pt":"Preferências"},
  "选择环境":{"en":"Select environment","fr":"Choisir un environnement","ru":"Выбрать среду","pt":"Selecionar ambiente"},
  "详情":{"en":"Details","fr":"Détails","ru":"Подробнее","pt":"Detalhes"},
  "已完成":{"en":"Completed","fr":"Achevé","ru":"Завершено","pt":"Concluído"},
  "失败":{"en":"Failed","fr":"Échec","ru":"Ошибка","pt":"Falhou"},
  "查看记录":{"en":"View log","fr":"Voir le journal","ru":"Открыть журнал","pt":"Ver registro"},
  "已启用":{"en":"Enabled","fr":"Activé","ru":"Включенный","pt":"Ativado"},
  "已停用":{"en":"Disabled","fr":"Handicapés","ru":"инвалид","pt":"Desativado"},
  "未添加":{"en":"Not added","fr":"Non ajouté","ru":"Не добавлено","pt":"Não adicionado"},
  "停用":{"en":"Disable","fr":"Désactiver","ru":"Отключить","native":true,"pt":"Desativar"},
  "启用":{"en":"Enable","fr":"Activer","ru":"Включить","native":true,"pt":"Ativar"},
  "移除":{"en":"Remove","fr":"Supprimer","ru":"Удалить","native":true,"pt":"Remover"},
  "返回修改":{"en":"Go back","fr":"Retourne","ru":"Вернуться назад","pt":"Voltar"},
  "交给 Hub 检查":{"en":"Check with Hub","fr":"Vérifier dans Hub","ru":"Проверить в Hub","pt":"Verificar no Hub"},
  "创建第一个环境后，就可以从这里开始。":{"en":"Create an environment to start.","fr":"Créez votre premier environnement.","ru":"Создайте первую среду.","pt":"Crie um ambiente para começar."},
  "更多":{"en":"More","fr":"Plus","ru":"Ещё","pt":"Mais"},
  "全部环境":{"en":"All environments","fr":"Tous","ru":"Все среды","pt":"Todos os ambientes"},
  "带扩展":{"en":"With mods","fr":"Avec mods","ru":"С модами","pt":"Com mods"},
  "固定":{"en":"Pinned","fr":"Épinglés","ru":"Закреплённые","pt":"Fixados"},
  "暂无匹配结果":{"en":"No matches","fr":"Aucun résultat","ru":"Ничего не найдено","pt":"Nenhum resultado"},
  "编辑":{"en":"Edit","fr":"Modifier","ru":"Изменить","pt":"Editar"},
  "服务状态":{"en":"Service status","fr":"État des services","ru":"Состояние служб","pt":"Status dos serviços"},
  "常用操作":{"en":"Quick actions","fr":"Accès rapide","ru":"Быстрые действия","pt":"Ações rápidas"},
  "上次游玩":{"en":"Last played","fr":"Dernière partie","ru":"Последний запуск","pt":"Última sessão"},
  "存档就绪":{"en":"Save ready","fr":"Sauvegarde prête","ru":"Сохранение готово","pt":"Save pronto"},
  "独立新档":{"en":"Fresh save","fr":"Nouvelle sauvegarde","ru":"Новое сохранение","pt":"Save novo"},
  "MOD 增强版":{"en":"Modded","fr":"Avec mods","ru":"С модами","native":true,"pt":"Com mods"},
  "当前进度":{"en":"Current progress","fr":"Progression","ru":"Прогресс","pt":"Progresso atual"},
  "诊断详情":{"en":"Diagnostics","fr":"Diagnostic","ru":"Диагностика","pt":"Diagnóstico"},
  "自动匹配":{"en":"Automatic","fr":"Automatique","ru":"Авто","pt":"Automático"},
  "环境名称":{"en":"Name","fr":"Nom","ru":"Название","pt":"Nome do ambiente"},
  "所需组件会在确认后准备。":{"en":"Components are prepared after confirmation.","fr":"Les composants seront préparés après confirmation.","ru":"Компоненты будут подготовлены после подтверждения.","pt":"O Hub prepara os componentes necessários depois da confirmação."},
  "检查并预览":{"en":"Check and preview","fr":"Vérifier et prévisualiser","ru":"Проверить и просмотреть","pt":"Verificar e pré-visualizar"},
  "高级设置":{"en":"Advanced","fr":"Options avancées","ru":"Дополнительно","pt":"Configurações avançadas"},
  "完成选择":{"en":"Done","fr":"Terminer","ru":"Готово","pt":"Concluir"},
  "浏览 MOD":{"en":"Browse mods","fr":"Parcourir les MOD","ru":"Обзор модов","pt":"Navegar por MODs"},
  "导入本地包":{"en":"Import package","fr":"Importer un paquet","ru":"Импорт пакета","pt":"Importar pacote"},
  "先到 MOD 中心下载或导入本地包。":{"en":"Get mods from the MOD Center or import a package.","fr":"Téléchargez ou importez un MOD.","ru":"Загрузите или импортируйте моды в центре.","pt":"Baixe MODs no Centro de MODs ou importe um pacote local."},
  "Hub 会核对实际改动，确认后才会应用。":{"en":"Hub will check the changes and ask you to confirm.","fr":"Hub vérifiera les modifications et demandera confirmation.","ru":"Hub проверит изменения и запросит подтверждение.","pt":"O Hub verificará as alterações e pedirá confirmação antes de aplicar."},
  "重置":{"en":"Reset","fr":"Réinitialiser","ru":"Сброс","pt":"Redefinir"},
  "未添加 MOD。可以直接使用当前版本。":{"en":"No mods selected. You can use this setup as is.","fr":"Aucun MOD. Cette configuration est prête.","ru":"Моды не выбраны. Можно использовать текущую сборку.","pt":"Nenhum MOD adicionado. Você pode usar a versão atual."},
  "探索社区":{"en":"Community","fr":"Communauté","ru":"сообщество","pt":"Comunidade"},
  "全部":{"en":"All","fr":"Tout","ru":"Все","pt":"Todos"},
  "已获取":{"en":"Acquired","fr":"Acquis","ru":"приобретенный","pt":"Obtido"},
  "获取":{"en":"Get","fr":"Obtenez","ru":"Давай.","pt":"Obter"},
  "暂时没有 MOD":{"en":"No mods yet","fr":"Aucun MOD","ru":"Пока нет модов","pt":"Ainda não há MODs"},
  "在这里下载 MOD，在环境配置里启用。":{"en":"Download mods here. Enable them in environment settings.","fr":"Téléchargez ici et activez dans l’environnement.","ru":"Загружайте моды здесь, включайте в настройках среды.","pt":"Baixe MODs aqui e ative-os nas configurações do ambiente."},
  "返回":{"en":"Back","fr":"Précédent","ru":"Назад","pt":"Voltar"},
  "返回选择":{"en":"Back to selection","fr":"Retour au choix","ru":"К выбору","pt":"Voltar à seleção"},
  "本地详情":{"en":"Local details","fr":"Détails locaux","ru":"Местные подробности","pt":"Detalhes locais"},
  "关闭环境后可创建备份。":{"en":"Stop the environment before backing up.","fr":"Arrêtez l’environnement avant de sauvegarder.","ru":"Остановите среду для резервного копирования.","pt":"Pare o ambiente antes de criar um backup."},
  "文件":{"en":"Files","fr":"Fichiers","ru":"Файлы","pt":"Arquivos"},
  "校验":{"en":"Verify","fr":"Vérifier","ru":"Проверить","pt":"Verificar"},
  "恢复为副本":{"en":"Restore as copy","fr":"Restaurer une copie","ru":"Восстановить копию","pt":"Restaurar como cópia"},
  "删除":{"en":"Delete","fr":"Supprimer","ru":"Удалить","pt":"Excluir"},
  "还没有备份":{"en":"No backups yet","fr":"Aucune copie","ru":"Пока нет резервных копий","pt":"Ainda não há backups"},
  "迁移需要两个环境。":{"en":"Migration requires two environments.","fr":"Deux environnements sont nécessaires.","ru":"Для переноса нужны две среды.","pt":"A migração requer dois ambientes."},
  "来源":{"en":"Source","fr":"Source","ru":"Источник","pt":"Origem"},
  "迁移到":{"en":"Destination","fr":"Destination","ru":"Назначение","pt":"Destino"},
  "在 Hub 中核对存档和迁移方式。":{"en":"Check the save and migration method in Hub.","fr":"Vérifiez le transfert dans Hub.","ru":"Выберите сохранение и способ переноса в Hub.","pt":"Verifique o save e o método de migração no Hub."},
  "迁移预览":{"en":"Review migration","fr":"Aperçu du transfert","ru":"Просмотр переноса","pt":"Prévia da migração"},
  "需要处理":{"en":"Action needed","fr":"Mesures nécessaires","ru":"Необходимые меры","pt":"Ação necessária"},
  "等待队列":{"en":"Pending tasks","fr":"En attente","ru":"Ожидающие задачи","pt":"Tarefas pendentes"},
  "查看队列":{"en":"View queue","fr":"Voir la file","ru":"К очереди","pt":"Ver fila"},
  "管理":{"en":"Manage","fr":"Gérer","ru":"Управление","pt":"Gerenciar"},
  "导入已有环境":{"en":"Import environment","fr":"Importer un environnement","ru":"Импорт среды","pt":"Importar ambiente"},
  "可用于游玩":{"en":"Playable","fr":"Jouable","ru":"играбельный","pt":"Jogável"},
  "可共享":{"en":"Shareable","fr":"Partageable","ru":"Для общего доступа","pt":"Compartilhável"},
  "文件大小包含共享资源，不能直接相加。":{"en":"Sizes include shared assets and are not additive.","fr":"Les tailles incluent les ressources partagées. Ne les additionnez pas.","ru":"Включены общие ресурсы. Размеры не суммируются.","pt":"Os tamanhos incluem recursos compartilhados e não podem ser somados diretamente."},
  "添加游戏文件后再创建环境。":{"en":"Add game files to create an environment.","fr":"Ajoutez les fichiers du jeu pour créer un environnement.","ru":"Добавьте файлы игры, чтобы создать среду.","pt":"Adicione os arquivos do jogo antes de criar um ambiente."},
  "目录路径仅在 Hub 中显示。":{"en":"Paths are only visible in Hub.","fr":"Chemins visibles uniquement dans Hub.","ru":"Пути видны только в Hub.","pt":"Os caminhos são exibidos apenas no Hub."},
  "统计占用":{"en":"Calculate usage","fr":"Calculer la taille","ru":"Рассчитать объём","pt":"Calcular uso"},
  "搭配快照":{"en":"Setup snapshots","fr":"Instantanés","ru":"Снимки сборки","pt":"Snapshots da configuração"},
  "简体中文":{"en":"简体中文","fr":"简体中文","ru":"简体中文","pt":"简体中文"},
  "语言":{"en":"Language","fr":"Langue","ru":"Язык","pt":"Idioma"},
  "减少界面动效":{"en":"Reduce motion","fr":"Réduire les animations","ru":"Уменьшить анимацию","pt":"Reduzir animações da interface"},
  "已开启":{"en":"On","fr":"Activé","ru":"Вкл.","pt":"Ativado"},
  "已关闭":{"en":"Closed","fr":"Fermé","ru":"Закрытый","pt":"Fechado"},
  "主题与外观":{"en":"Appearance","fr":"Apparence","ru":"Внешний вид","pt":"Aparência"},
  "更换主题":{"en":"Change theme","fr":"Changer de thème","ru":"Сменить тему","pt":"Trocar tema"},
  "主题库":{"en":"Themes","fr":"Thèmes","ru":"Темы","pt":"Biblioteca de temas"},
  "使用中":{"en":"Active","fr":"Actif","ru":"Активна","pt":"Ativo"},
  "预览":{"en":"Preview","fr":"Aperçu","ru":"Просмотр","pt":"Prévia"},
  "返回内置主题":{"en":"Built-in themes","fr":"Thèmes intégrés","ru":"Встроенные темы","pt":"Temas integrados"},
  "存储位置":{"en":"Storage location","fr":"Lieu de stockage","ru":"Место хранения","pt":"Local de armazenamento"},
  "更改位置":{"en":"Change location","fr":"Changer d'emplacement","ru":"Изменить местоположение","pt":"Alterar local"},
  "备份提醒":{"en":"Backup reminders","fr":"Rappels","ru":"Напоминания о копиях","pt":"Lembretes de backup"},
  "快速查找":{"en":"Quick find","fr":"Accès rapide","ru":"Быстрый поиск","pt":"Busca rápida"},
  "搜索环境和页面":{"en":"Search environments and pages","fr":"Rechercher une page ou un environnement","ru":"Поиск сред и страниц","pt":"Pesquisar ambientes e páginas"},
  "搜索":{"en":"Search","fr":"Rechercher","ru":"Поиск","pt":"Pesquisar"},
  "恢复内置主题":{"en":"Restore built-in theme","fr":"Rétablir le thème intégré","ru":"Вернуть встроенную тему","pt":"Restaurar tema integrado"},
  "右下角 RF4 Hub 可随时打开内置界面。":{"en":"Use RF4 Hub at the bottom right to open the built-in view.","fr":"Le bouton RF4 Hub en bas à droite ouvre la vue intégrée.","ru":"Кнопка RF4 Hub справа внизу открывает стандартный интерфейс.","pt":"O RF4 Hub no canto inferior direito abre a interface integrada a qualquer momento."},
  "上一页":{"en":"Previous","fr":"Précédent","ru":"Назад","pt":"Anterior"},
  "下一页":{"en":"Next","fr":"Suivant","ru":"Далее","pt":"Próxima"},
  "请输入环境名称":{"en":"Enter a name","fr":"Saisissez un nom","ru":"Введите имя","pt":"Digite um nome para o ambiente"},
  "纯净版服务端已锁定":{"en":"Vanilla server locked","fr":"Serveur Vanilla verrouillé","ru":"Сервер Vanilla заблокирован","pt":"Servidor original bloqueado"},
  "预览中，请在 Hub 中操作。":{"en":"Use the Hub to perform this action.","fr":"Action disponible dans Hub.","ru":"Это действие доступно в Hub.","pt":"Em prévia, execute esta ação no Hub."},
  "无法处理该请求，请打开内置界面检查。":{"en":"Check the setup in the built-in view.","fr":"Vérifiez la configuration dans l’interface intégrée.","ru":"Проверьте настройки в стандартном интерфейсе.","pt":"Não foi possível processar a solicitação. Abra a interface integrada para verificar."},
  "按名称排序":{"en":"Sort by name","fr":"Trier par nom","ru":"По имени","pt":"Nome A–Z"},
  "按最近游玩排序":{"en":"Sort by last played","fr":"Dernières parties","ru":"По времени игры","pt":"Ordenar por última sessão"},
  "按 MOD 数量排序":{"en":"Sort by MOD count","fr":"Nombre de MOD","ru":"По числу модов","pt":"Ordenar por quantidade de MODs"},
  "切换环境":{"en":"Switch environment","fr":"Changer d’environnement","ru":"Выбрать среду","pt":"Alternar ambiente"},
  "列表密度":{"en":"Row density","fr":"Densité des lignes","ru":"Плотность списка","pt":"Densidade da lista"},
  "当前选择":{"en":"Selection","fr":"Sélection","ru":"Выбрано","pt":"Seleção atual"},
  "显示摘要":{"en":"Show summary","fr":"Afficher le résumé","ru":"Показать описание","pt":"Mostrar resumo"},
  "收起摘要":{"en":"Hide summary","fr":"Masquer le résumé","ru":"Скрыть описание","pt":"Ocultar resumo"},
  "放大":{"en":"Zoom in","fr":"Zoom avant","ru":"Увеличить","pt":"Aumentar zoom"},
  "缩小":{"en":"Zoom out","fr":"Zoom arrière","ru":"Уменьшить","pt":"Diminuir zoom"},
  "居中":{"en":"Recenter","fr":"Recentrer","ru":"По центру","pt":"Centralizar"},
  "环境地图":{"en":"Environment map","fr":"Carte des environnements","ru":"Карта сред","pt":"Mapa dos ambientes"},
  "拖动地图，点击图钉切换环境。":{"en":"Drag to pan. Select a pin to switch environments.","fr":"Déplacez la carte et choisissez un repère pour changer d’environnement.","ru":"Перетаскивайте карту и выбирайте метки для смены среды.","pt":"Arraste o mapa e clique em um marcador para alternar de ambiente."}
}
const E=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))
const pad=n=>(''+n).padStart(2,'0')
const ico=(key='info')=>`<svg aria-hidden="true" viewBox="0 0 24 24" class="ico i-${key}" fill="${key==='play'?'currentColor':'none'}" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="${icons[key]||icons.info}"/></svg>`
const art=(i,cls='')=>`<i aria-hidden="true" class="sprite art-${i%4} ${cls}"></i>`
const attrs=(doIt,k='')=>`type="button" data-do="${E(doIt)}" data-key="${E(k)}"`
const tap=(action,key,inside,cls='',title='',extra='')=>`<button ${attrs(action,key)} class="${cls}" ${title?'title="'+E(title)+'" aria-label="'+E(title)+'"':''} ${extra}>${inside}</button>`
const measure=n=>{const k=n?Math.max(0,Math.min(4,Math.floor(Math.log2(n)/10))):0;return Number(((n||0)/1024**k).toFixed(k>1?1:0))+' '+['B','KiB','MiB','GiB','TiB'][k]}
const amount=w=>w?.mods?.filter(m=>m.enabled).length||0
const name=w=>`<span class="name" title="${E(w?.name)}">${E(w?.name)}</span>`

const titles={home:'首页',worlds:'我的环境',world:'环境详情',overview:'概览',config:'环境配置',
  diagnose:'历史与诊断',editor:'新建环境',chooser:'选择 MOD',review:'确认变更',detail:'MOD 详情',
  mods:'MOD 中心',library:'资料库',servers:'本地服务',framework:'运行组件',external:'外部目录',space:'存储空间',
  saves:'存档与备份',archive:'全部备份',transfer:'存档迁移',history:'任务与记录',appearance:'设置',
  storage:'存储与备份',gallery:'自由主题',help:'帮助与关于'}
const navItems=['home','worlds','mods','saves','library','history','appearance']
const glyph=p=>({appearance:'prefs',storage:'disk',gallery:'palette',help:'info',servers:'server',
  space:'disk',external:'folder',framework:'mods',editor:'plus',world:'worlds',config:'prefs',diagnose:'history',chooser:'mods',
  overview:'layout',review:'check',detail:'info',archive:'saves',transfer:'swap'})[p]||p
const mainTabs={worlds:['world','overview','config','diagnose'],library:['library','servers','framework','external','space'],
  saves:['saves','archive','transfer'],appearance:['appearance','gallery','storage','help']}
const group=p=>Object.keys(mainTabs).find(k=>mainTabs[k].includes(p))||
  (['editor','review','chooser'].includes(p)?'worlds':p==='detail'?'mods':p)
const primary={start:'启动游戏',resume:'继续游戏',startService:'启动服务',progress:'查看状态',
  login:'打开登录器',returnGame:'返回游戏',focusLogin:'返回登录器',copy:'创建副本',addGame:'添加游戏文件',
  inspect:'查看状态',checkFiles:'检查游戏文件',blocked:'查看启动条件',unarchive:'取消归档'}
const status={idle:'可以启动',game:'游戏运行中',archived:'已归档',ready:'服务已就绪',launching:'游戏启动中',
  joining:'等待登录',waiting:'等待服务就绪',partial:'部分服务运行中',legacy:'仅供复用',fault:'需要检查',busy:'等待切换'}
const tasks={backup:'创建备份',apply:'应用配置',create:'新建环境',start:'启动游戏',community:'刷新名录',
  stop:'关闭环境',login:'打开登录器',verify:'检查环境',download:'下载',checkBackup:'校验备份',restore:'恢复备份',
  import:'导入',build:'准备运行组件',transfer:'存档迁移',mod:'添加 MOD',removeWorld:'移除环境',acquire:'下载 MOD'}
const root=document.getElementById('app')
let state=hub.getState(), view, app, lastPage='', draft, chosenMod, lastModPage, previousId='', timer
const local={section:'',filter:'all',order:'recent',query:'',range:'all',start:0,focus:0}
const t=k=>dictionary[k]?.[state.language]||dictionary[k]?.en||k
const title=p=>t(titles[p])
const when=(s,clock=false)=>{
  if(!s) return t('尚未启动')
  const d=new Date(s)
  if(isNaN(d)) return '—'
  const date=pad(d.getMonth()+1)+'/'+pad(d.getDate())
  return date+(clock?' '+pad(d.getHours())+':'+pad(d.getMinutes()):'')
}
const edition=w=>t(w?.client ? w.server?'双端增强':'客户端增强' : w?.server?'服务端增强':'纯净版')
const label=w=>w?.modDrift&&!w.current?t('核对后台 MOD'):t(primary[w?.primary]||'检查环境')
const stateText=w=>w?.modDrift&&!w.current?t('待核对 MOD'):t(status[w?.status]||'本地单机')
const modSide=m=>t(m?.server ? m.client?'双端':'服务端':'客户端')
const btn=(act,k,text='',icon='',c='',titleText='')=>tap(act,k,(icon?ico(icon):'')+
  (text?`<span>${E(t(text))}</span>`:''),'btn '+c+(text?'':' square'),titleText?t(titleText):'')
const goto=(p,caption=titles[p],ico=glyph(p),c='')=>btn('go',p,caption,ico,c)
const host=(p,caption='在 Hub 中打开',c='')=>btn('native',p,caption,'external',c)
const val=(a,b)=>`<div class="value"><small>${t(a)}</small><b>${E(b)}</b></div>`
const running=w=>`<span class="state ${w?.current?'online':''}"><i></i>${stateText(w)}</span>`
const identity=w=>`<div class="meta"><span>${edition(w)}</span><span>${amount(w)} MOD</span>${w.game?'<span>'+E(w.game)+'</span>':''}</div>`

const play=(w,extra='')=>w?btn('start',w.id,label(w),w.primary==='blocked'?'info':'play','primary launch '+extra):goto('editor','新建环境','plus','primary launch')
const setup=w=>w?btn('config',w.id,'环境配置','prefs','setup'):''
const stop=w=>w?.current?btn('stop',w.id,'关闭环境','power','danger'):''
const controls=w=>`<div class="actions">${play(w)}${setup(w)}${stop(w)}</div>`
const pages=(tabs=navItems,transform=(p,i)=>ico(glyph(p))+`<span>${title(p)}</span>`)=>tabs.map((p,i)=>
  tap('go',p,transform(p,i),group(state.page)===p?'here':'',title(p),group(state.page)===p?'aria-current="page"':'')).join('')
const pager=(w,worlds)=>worlds.length<2?'':`<div class="pager">${btn('step','-1','','left','','上一个环境')}<b>${pad(worlds.indexOf(w)+1)}</b><small>/ ${pad(worlds.length)}</small>${btn('step','1','','right','','下一个环境')}</div>`
const nav=(...args)=>`<nav aria-label="${t('主菜单')}">${pages(...args)}</nav>`
const compact=(s=state)=>`<div class="summary">${val('我的环境',s.worlds.filter(x=>!x.archived).length)}${val('本地储备',s.mods.length)}${val('全部备份',s.backups.length)}</div>`
const badge=s=>`<span class="badge">${E(s)}</span>`
const pick=(w,content,extra='')=>tap('pick',w.id,content,'pick '+extra+(w.id===view.w?.id?' selected':''),w.name,'aria-pressed="'+(w.id===view.w?.id)+'"')
const quick=(array=['editor','mods','saves'],arts=[0,1,2],cls='')=>`<section class="quick ${cls}">${array.map((p,i)=>tap('go',p,art(arts[i]??i)+
  `<span><strong>${title(p)}</strong><small>${p==='editor'?t('独立存档'):p==='mods'?state.mods.length+' MOD':p==='saves'?state.backups.length+' · '+t('备份'):p==='space'?measure(state.available):p==='worlds'?state.worlds.length+' · '+t('环境'):''}</small></span>`+ico('right'))).join('')}</section>`
const eventTitle=e=>t(tasks[e.task]||'操作记录')
const idName=id=>state.worlds.find(x=>x.id===id)?.name||'RF4 Hub'
const recent=(count=3)=>`<section class="log"><div class="cap"><h3>${t('最近动态')}</h3>${goto('history','全部记录','arrow','quiet')}</div>${state.events.slice(0,count).map(e=>tap('event',e.worldId,
 ico(({create:'plus',apply:'prefs',backup:'saves'})[e.task]||'history')+`<strong>${eventTitle(e)}</strong><span>${E(idName(e.worldId))}</span><time>${when(e.when,true)}</time>`)).join('') || `<small>${t('暂无记录')}</small>`}</section>`
const space=()=>tap('go','space',ico('disk')+`<span>${t('可用空间')}</span><b>${measure(state.available)}</b>`,'disk',t('可用空间')+' '+measure(state.available))
const releaseTitle = r => t(r.archived?'已下架':r.channel==='stable'?'正式版':r.channel==='preview'?'预览版':'源码')+
  ' · '+(r.tag?.replace(/^preview-/,'')||r.commit.slice(0,8))
const releaseRef = key => {
  const r=state.builds?.find(x=>x.commit===key)
  return key==='latest'?t('最新兼容版本'):r?releaseTitle(r):(key||'').slice(0,8)
}
const versionFields=()=>{
  const stock=draft.stock
  const field=(title,attr,items,value)=>'<label class="field">'+t(title)+'<select data-revision="'+attr+'">'+
    items.map(([k,x])=>'<option value="'+E(k)+'"'+(k===value?' selected':'')+'>'+E(x)+'</option>').join('')+'</select></label>'
  const suitable=(r,side)=>r[side+'Available']!==false && (side==='client'||r.stock===stock)
  const paired=draft.client && draft.server && !draft.separate && draft.clientRevision===draft.serverRevision &&
    (draft.clientRevision==='latest' || state.builds.some(r=>r.commit===draft.clientRevision && suitable(r,'server') && suitable(r,'client')))
  const controls=(paired?['paired']:['client','server']).map(side=>{
    if(!draft[side]&&!paired) return ''
    const key=side+'Revision', current=paired?draft.serverRevision:draft[key]
    const list=[['latest',t('最新兼容版本')]]
    const sides=paired?['server','client']:[side]
    for(const r of state.builds||[]){
      if(!sides.every(k=>suitable(r,k)) && r.commit!==current) continue
      const ready=sides.every(k=>state.components.some(c=>c.kind===(k==='client'?'framework':'enhanced')&&c.revision===r.commit))
      list.push([r.commit,(ready?'✓ ':'')+releaseTitle(r)+(r.date?' · '+r.date:'')])
    }
    if(!paired) for(const c of state.components){
      if(c.kind!==(side==='client'?'framework':'enhanced') || !c.revision || list.some(([k])=>k===c.revision) ||
        side==='server' && c.version.split('+')[0]!==stock) continue
      list.push([c.revision,'✓ '+c.version+' · '+c.revision.slice(0,8)])
    }
    return field(paired?'双端增强版本':side==='client'?'客户端增强版本':'服务端增强版本',key,list,current)
  }).join('')
  const service=!draft.id && state.services?.length>1?field('服务端','stock',state.services.map(x=>[x,x]),stock):''
  const pairToggle=draft.client && draft.server?btn('linkVersions',paired?'split':'link',paired?'分别选择':'统一版本','','quiet'):''
  const rec=state.builds.find(r=>(!draft.server||suitable(r,'server'))&&(!draft.client||suitable(r,'client')))
  const latest=['client','server'].some(side=>draft[side]&&draft[side+'Revision']==='latest')
  return service||controls?'<section class="releases"><div class="buildFields">'+service+controls+'</div>'+
    (controls?'<div class="bar"><small>'+E(latest&&rec?releaseTitle(rec):stock)+'</small>'+pairToggle+
      btn('refreshBuilds','','检查增强版本','refresh','quiet')+'</div>':'')+'</section>':''
}
const initDraft=(w=null)=>({
  clientRevision:w?.clientRevision||'latest',serverRevision:w?.serverRevision||'latest',
  stock:w?.service?.split('+')[0]||state.services?.[0]||'',
  id:w?.id||'',name:w?.name||t('我的湖畔'),client:!!w?.client,server:!!w?.server,mods:w?w.mods.map(x=>({...x})):[]
})
const modFor=id=>state.mods.find(x=>x.key===id)||state.community.find(x=>x.key===id)
function disableDependents(ids){
  const off=new Set(ids)
  let more=true
  while(more){
    more=false
    for(const slot of draft.mods){
      const m=modFor(slot.id)
      if(slot.enabled && m && (off.has(m.id)||m.dependencies?.some(id=>off.has(id)))){
        off.add(m.id)
        slot.enabled=false
        more=true
      }
    }
  }
  draft.mods=draft.mods.filter(slot=>slot.enabled||!slot.id.startsWith('@mod:'))
}
function choose(id){
  const m=modFor(id)
  if(!m) return
  const current=draft.mods.find(x=>x.id===id)
  if(current?.enabled) return disableDependents([m.id])
  const seen=new Set()
  const include=(m,auto)=>{
    if(seen.has(m.id)) return
    seen.add(m.id)
    draft.mods=draft.mods.filter(x=>x.id===m.key||modFor(x.id)?.id!==m.id)
    const slot=draft.mods.find(x=>x.id===m.key)
    if(!slot) draft.mods.push({id:m.key,enabled:true,automatic:auto})
    else {slot.enabled=true;if(!auto)slot.automatic=false}
    if(m.client) draft.client=true
    if(m.server) draft.server=true
    for(const dep of m.dependencies||[]){
      const known=draft.mods.map(x=>modFor(x.id)).find(x=>x?.id===dep)
      const game=view.w?.game||state.games.find(x=>x.ready)?.version
      const matches=state.mods.filter(x=>x.id===dep&&!x.nativePatch&&(!state.modApi||x.api===state.modApi)&&
        (!game||!x.game||x.game==='*'||x.game===game))
      const next=known||(matches.length===1?matches[0]:null)
      if(next) include(next,true)
    }
  }
  const previous=JSON.parse(JSON.stringify(draft))
  include(m,false)
  if(draft.server && draft.id && view.w?.locked){
    draft=previous
    notify('纯净版服务端已锁定')
  }
}
function disable(side) {
  draft[side]=!draft[side]
  if(!draft[side]) disableDependents(draft.mods.map(x=>modFor(x.id)).filter(x=>x?.[side]).map(x=>x.id))
}
const link=(p,id,label,icon,c)=>btn(p,id,label,icon,c)
const records=(v)=>{
  const {w,s,worlds,p}=v
  let titleText=title(p),tools='',tabs='',aside='',before='',after='',caption='',rows=[],filters='',empty='',search=false
  const show=(icon,name,sub='',tag='',desc='',ops='',on='',key='',tone='')=>
    rows.push({icon,name,sub,tag,desc,ops,on,key,tone})
  const bar=(a,cls='')=>a?`<div class="bar ${cls}">${a}</div>`:''
  const pane=(text,heading='')=>`<section class="pane">${heading?'<h3>'+t(heading)+'</h3>':''}${text}</section>`
  const notice=(text,icon='info')=>`<p class="notice">${ico(icon)}<span>${E(t(text))}</span></p>`
  const options=(k,choices)=>bar(choices.map(([id,label,count])=>tap(k,id,
    `<span>${t(label)}</span>${count===undefined?'':`<b>${count}</b>`}`,local[k]===id?'chosen':'',
    '','aria-pressed="'+(local[k]===id)+'"')).join(''),'filter')
  const worldTabs=mainTabs[group(p)]
  if(worldTabs && worldTabs.includes(p)) tabs=bar(worldTabs.map(x=>goto(
    x,x==='world'?'环境':x==='library'?'游戏文件':x==='appearance'?'偏好设置':titles[x], '',
    x===p?'chosen':'')).join(''),'tabs')
  const selectWorld=(act='pick',key=w?.id,items=worlds)=>`<select data-change="${act}" aria-label="${t('选择环境')}">${items.map(x=>`<option value="${E(x.id)}" ${x.id===key?'selected':''}>${E(x.name)}</option>`).join('')}</select>`
  const worldSummary=x=>pane(`<div class="cap">${running(x)}${x.current?stop(x):''}</div>
    <h3>${name(x)}</h3>${identity(x)}${bar(play(x)+btn('world',x.id,'详情','right'))}`)
  const listEvents=events=>events.forEach(e=>show(
    e.state==='ok'?'check':'history',eventTitle(e),idName(e.worldId),when(e.when,true),
    t(e.state==='ok'?'已完成':e.state==='error'||e.state==='failed'?'失败':'查看记录'),
    '',e.worldId?'event':'native',e.worldId||'history',e.state==='ok'?'':'alert'))
  const stat=()=>pane(compact()+space())
  const paneCtrl=(icon,label,value,button)=>pane(`<span class="caption">${ico(icon)}${t(label)}</span>
     <h3>${E(value)}</h3>${bar(button)}`)
  const pickMod=m=>{
    if(!m) return
    const slot=draft.mods.find(x=>x.id===m.key)
    const selected=!!slot?.enabled
    const requirements=m.dependencies?.length ? t('前置 MOD')+' · '+m.dependencies.join(', ') : ''
    show('mods',m.name,modSide(m)+' · '+m.version,t(selected?slot.automatic?'前置 MOD':'已启用':slot?'已停用':'未添加'),
      [requirements,m.description].filter(Boolean).join(' · '),
      btn('info',m.key,'详情','','quiet')+btn('toggle',m.key,selected?'停用':'启用',selected?'check':'plus',selected?'chosen':'')+
      (slot?btn('drop',m.key,'','minus','danger','移除'):''),'toggle',m.key,selected?'active':'')
  }
  const setupNav=()=>bar(btn('returnDraft','','返回修改','left')+
    btn('review','','交给 Hub 检查','check','primary'))
  const saveCount=s.backups.filter(x=>x.worldId===w?.id).length
  function noWorld(){
    tools=goto('editor','新建环境','plus','primary')+host('library','添加游戏文件')
    empty=t('创建第一个环境后，就可以从这里开始。')
    aside=stat()
  }
  switch(p) {
    case 'worlds': {
      tools=goto('editor','新建环境','plus','primary')+host(p,'更多')
      tabs=options('filter',[['all','全部环境',worlds.length],['mods','带扩展'],['pinned','固定'],['archived','已归档']])
      const pool=s.worlds.filter(x=>local.filter==='archived'?x.archived:!x.archived &&
        (local.filter==='all'||local.filter==='mods'&&amount(x)||local.filter==='pinned'&&x.pinned))
      for(const x of pool)show(x.pinned?'pin':'worlds',x.name,edition(x)+' · '+amount(x)+' MOD',
        stateText(x),x.game+'  /  '+when(x.lastRun,true),
        x.archived?btn('world',x.id,'详情','info'):btn('config',x.id,'环境配置','prefs')+play(x)+stop(x),
        'world',x.id,x.current?'active':'')
      search=true
      aside=w?worldSummary(w):stat()
      empty=t(s.worlds.length?'暂无匹配结果':'创建第一个环境后，就可以从这里开始。')
      break
    }

    case 'home': break
    case 'world': case 'overview': case 'diagnose': {
      if(!w){noWorld();break}
      titleText=w.name
      caption=title(p)+' · '+stateText(w)
      tools=selectWorld('pick',w.id,s.worlds)+play(w)+stop(w)
      aside=pane(bar(setup(w)+btn('edit',w.id,'编辑','prefs')+btn('clone',w.id,'创建副本','copy')+
        (w.panel?btn('admin',w.id,'服务状态','server'):'')+btn('native',p,'更多','external','quiet')),'常用操作')
      if(p==='world'){
        show('layout',title('overview'),w.game,edition(w),t('上次游玩')+' · '+when(w.lastRun,true),'','go','overview')
        show('prefs',title('config'),w.service,amount(w)+' MOD',t('选择 MOD'),'','go','config')
        show('saves',title('saves'),t(w.hasSave?'存档就绪':'独立新档'),saveCount,t('创建备份'),'','go','saves')
        show('history',title('diagnose'),t('最近动态'),w.issues,t('检查环境'),'','go','diagnose')
      } else if(p==='overview'){
        show('layout',t('客户端'),w.game,t(w.client?'MOD 增强版':'纯净版'),'','','go','config')
        show('server',t('服务端'),w.service,t(w.server?'MOD 增强版':'纯净版'),'','','go','config')
        show('saves',t('当前进度'),t(w.hasSave?'存档就绪':'独立新档'),saveCount,'','','go','saves')

        for(const m of w.mods) {
          const pkg=modFor(m.id)
          show('mods',pkg?.name||'MOD',pkg?.version||'',t(m.enabled?'已启用':'已停用'),'','','go','config')
        }
      } else {
        before=bar(btn('verify',w.id,'检查环境','check')+host('diagnose','诊断详情')+btn('remove',w.id,'移除环境','','danger'))
        listEvents(s.events.filter(e=>e.worldId===w.id))
        empty=t('暂无记录')
      }
      break
    }
    case 'editor': case 'config': case 'chooser': case 'review': {
      if(!w && p==='config') {noWorld();break}
      const original=s.worlds.find(x=>x.id===draft.id)
      const creation=!draft.id
      const back=creation?'editor':'config'
      const n=draft.mods.filter(x=>x.enabled).length
      const switches=['client','server'].map(side=>{
        const on=draft[side]
        const title=t(side==='client'?'客户端':'服务端')
        const ver=side==='client'?original?.game||s.games[0]?.version:original?.service||s.components.find(x=>x.kind==='server')?.version
        return tap('edition',side,
          ico(side==='client'?'layout':'server')+`<span><small>${title} · ${E(ver||t('自动匹配'))}</small><b>${t(on?'MOD 增强版':'纯净版')}</b></span><i></i>`,
          'edition '+(on?'on':''),title,'role="switch" aria-checked="'+on+'"')
      }).join('')
      caption=creation?t('新建环境'):draft.name
      aside=pane(`<h3 data-draft>${E(draft.name||t('环境名称'))}</h3>${identity(draft)}`+
        notice('所需组件会在确认后准备。')+
        (p==='review'?setupNav():bar(goto('review','检查并预览','arrow','primary'))))
      if(!creation && p==='config') tools=selectWorld()+btn('configure',draft.id,'高级设置','prefs')
      if(p==='config'&&original?.server&&!original.current)
        tools+=btn('checkMods',draft.id,'核对后台 MOD','refresh',original.modDrift?'primary':'quiet')
      if(p==='chooser') {
        tools=goto(back,'完成选择','check','primary')
        tabs=options('filter',[['all','本地储备',s.mods.length],['community','探索社区',s.community.length],['enabled','已启用',n],['client','客户端'],['server','服务端']])
        search=true
        if(local.filter==='community') {
          for(const m of s.community) pickMod(s.mods.find(x=>x.id===m.id&&x.version===m.version)||m)
          after=notice('预览会缓存所选 MOD，读取清单后再确认安装。')
        }
        for(const m of [...s.mods,...s.community.filter(x=>draft.mods.some(k=>k.id===x.key))]) {
          if(local.filter==='all'&&!m.key.startsWith('@mod:')||local.filter==='enabled'&&draft.mods.some(x=>x.id===m.key&&x.enabled)||
            ['client','server'].includes(local.filter)&&m[local.filter]) pickMod(m)
        }
        if(!s.mods.length && local.filter!=='community') after=bar(btn('filter','community','探索社区','mods')+btn('importMod','','导入本地包','plus'))
        empty=t(s.mods.length?'暂无匹配结果':'先到 MOD 中心下载或导入本地包。')
      } else if(p==='review'){
        tools=btn('returnDraft','','返回修改','left')
        const kind=on=>t(on?'MOD 增强版':'纯净版')
        for(const key of ['client','server']) show(key==='server'?'server':'layout',t(key==='client'?'客户端':'服务端'),
          original?kind(original[key]):t('新建环境'),kind(draft[key])+(draft[key]?' · '+releaseRef(draft[key+'Revision']):''),'', '', 'returnDraft','',
          original?.[key]===draft[key] && original?.[key+'Revision']===draft[key+'Revision']?'':'active')
        const all=new Set([...(original?.mods||[]),...draft.mods].map(x=>x.id))
        for(const key of all) {
          const prev=original?.mods.find(x=>x.id===key)
          const next=draft.mods.find(x=>x.id===key)
          show('mods',modFor(key)?.name||'MOD',t(prev?prev.enabled?'已启用':'已停用':'未添加'),
            t(!next?'移除':next.enabled?'已启用':'已停用'),'','','go','chooser',prev?.enabled!==next?.enabled?'active':'')
        }
        after=notice('Hub 会核对实际改动，确认后才会应用。')
      } else {
        if(creation) {
          tabs=''
          tools=btn('new','','高级设置','prefs')
          before=`<label class="field">${t('环境名称')}<input id="draftName" maxlength="36" value="${E(draft.name)}" /></label>`
        }
        before+=`<div class="editions">${switches}</div>`+versionFields()+bar(goto('chooser','选择 MOD','plus')+
          badge(n+' '+t('已启用'))+(draft.id?btn('undo','','重置','refresh','quiet'):''))
        draft.mods.map(x=>modFor(x.id)).forEach(pickMod)
        empty=t('未添加 MOD。可以直接使用当前版本。')
      }
      break
    }

    case 'mods': case 'detail': {
      const localPack=m=>s.mods.find(x=>x.id===m.id && x.version===m.version)
      const obtained=m=>!!localPack(m)
      const index=local.section==='local'?s.mods:s.community
      aside=paneCtrl('mods','本地储备',s.mods.length+' MOD',w?setup(w):goto('editor'))
      if(p==='mods') {
        tabs=options('section',[['community','探索社区',s.community.length],['local','本地储备',s.mods.length]])
        tools=btn('importMod','','导入本地包','plus','primary')+btn('refreshMods','','刷新名录','refresh')
        filters=options('filter',[['all','全部'],['client','客户端'],['server','服务端'],['both','双端']])
        search=true
        for(const m of index){
          if(local.filter==='both'&&!(m.client&&m.server)) continue
          if(['client','server'].includes(local.filter)&&!m[local.filter]) continue
          const key=m.key||m.id
          const action=m.key?'info':'listing'
          show('mods',m.name,[m.author,m.version].filter(Boolean).join(' · '),modSide(m),m.description,
            btn(action,key,'详情','info')+
            (obtained(m)?badge(t('已获取')):btn('getMod',m.id,'获取','download','primary')),action,key)
        }
        empty=t(index.length?'暂无匹配结果':'暂时没有 MOD')
        after=notice('在这里下载 MOD，在环境配置里启用。')
      } else {
        const m=chosenMod||s.mods[0]||s.community[0]
        tools=btn('backMod','','返回','back')
        if(m){
          titleText=m.name
          caption=m.author+' · '+m.version
          show('mods',modSide(m),m.game||'RF4',m.version,m.description,
            lastModPage==='chooser'||lastModPage==='config'||lastModPage==='editor'?
              btn('backMod','','返回选择','back'):obtained(m)?badge(t('已获取')):btn('getMod',m.id,'获取','download','primary'))
          const local=localPack(m)
          const source=local||m
          if(source.dependencies?.length) show('mods',t('前置 MOD'),source.dependencies.join(', '))
          if(source.loadAfter?.length) show('history',t('排序参考'),source.loadAfter.join(', '))
          if(local) {
            for(const x of worlds.filter(x=>x.mods.some(slot=>slot.id===local.key)))
              show('worlds',x.name,edition(x),amount(x)+' MOD','','','config',x.id)
          }
          aside=pane(art(1,'large')+bar(goto('mods')+host('mods','本地详情')))
        }
      }
      break
    }
    case 'saves': case 'archive': {
      const all=p==='archive'
      const backups=s.backups.filter(x=>all||x.worldId===w?.id)
      const total=backups.reduce((a,b)=>a+b.bytes,0)
      if(!all && !w) {noWorld();break}
      tools=(all?'':selectWorld())+(w?.hasSave && !w.current?
        btn('backup',w.id,'创建备份','plus','primary'):'')+host(p,'更多')
      search=all||backups.length>4
      aside=paneCtrl('saves','备份',measure(total),goto('space'))+
        (w&&!all?pane(`<h3>${name(w)}</h3>`+notice(w.current?'关闭环境后可创建备份。':w.hasSave?'存档就绪':'独立新档')):'')

      for(const b of [...backups].sort((a,b)=>b.created.localeCompare(a.created))) show(
        'saves',b.name,when(b.created,true),measure(b.bytes),b.count+' '+t('文件'),
        btn('checkSave',b.id,'校验','check')+btn('restore',b.id,'恢复为副本','copy')+
        btn('deleteSave',b.id,'删除','','danger'))
      empty=t('还没有备份')
      break
    }
    case 'transfer': {
      const target=worlds.find(x=>x.id===local.destination && x!==w)||worlds.find(x=>x!==w)
      if(!target) {empty=t('迁移需要两个环境。');tools=goto('editor');break}
      before=`<section class="pair"><label class="field">${t('来源')}${selectWorld()}</label>${ico('swap')}
        <label class="field">${t('迁移到')}${selectWorld('destination',target.id,worlds.filter(x=>x!==w))}</label></section>`
      show('saves',w.name,w.service,edition(w),t(w.hasSave?'存档就绪':'独立新档'))
      show('saves',target.name,target.service,edition(target),t(target.hasSave?'存档就绪':'独立新档'))
      aside=pane(notice('在 Hub 中核对存档和迁移方式。')+bar(btn('transfer',target.id,'迁移预览','swap','primary')))
      break
    }
    case 'history': {
      search=true
      tools=host(p,'全部记录')
      tabs=options('filter',[['all','最近动态',s.events.length],['failed','需要处理']])
      listEvents(s.events.filter(x=>local.filter==='all'||x.state!=='ok'))
      aside=paneCtrl('history','等待队列',s.pending,host('history','查看队列'))
      empty=t('暂无记录')
      break
    }
    case 'library': case 'external': case 'space': case 'servers': case 'framework': {
      tools=host(p,'管理','primary')
      aside=stat()
      if(p==='library'){
        tools=btn('add','','添加游戏文件','plus','primary')+btn('existing','','导入已有环境','folder')
        for(const g of s.games) show('folder','RF4 '+g.version,measure(g.bytes),t(g.ready?'可用于游玩':'仅供复用'),
          t('可共享')+' · '+measure(g.shared),host(p,'详情')+(g.ready?goto('editor'):''))
        after=notice('文件大小包含共享资源，不能直接相加。')
        empty=t('添加游戏文件后再创建环境。')
      } else if(p==='external'){
        show('folder',t('外部目录'),t('导入已有环境'),s.externalCount,'',btn('existing','','导入','plus'))
        after=notice('目录路径仅在 Hub 中显示。')
      } else if(p==='space'){
        tools=btn('measure','','统计占用','chart','primary')+host(p,'管理')
        show('disk',t('可用空间'),t('资料库'),measure(s.available),'','','native','space')
        show('saves',t('全部备份'),s.backups.length+' '+t('备份'),measure(s.backups.reduce((a,b)=>a+b.bytes,0)),'','','go','archive')
        show('copy',t('搭配快照'),t('存储与备份'),s.snapshotCount,'','','native','space')
        show('mods',t('本地储备'),s.mods.length+' MOD',measure(s.mods.reduce((a,b)=>a+b.bytes,0)),'','','go','mods')
        aside=pane(notice('文件大小包含共享资源，不能直接相加。')+bar(goto('storage')))
      } else {
        if(p==='framework') {
          tools=btn('refreshBuilds','','检查增强版本','refresh')+host(p,'管理')
          for(const r of s.builds||[]){
            const client=s.components.some(x=>x.kind==='framework'&&x.revision===r.commit)
            const server=s.components.some(x=>x.kind==='enhanced'&&x.revision===r.commit)
            const options=(client?badge('✓ '+t('客户端')):r.clientAvailable===false?'':btn('prepareClient',r.commit,r.channel==='source'?'构建客户端':'安装客户端','download'))+
              (server?badge('✓ '+t('服务端')):r.serverAvailable===false?'':btn('prepareServer',r.commit,'构建服务端','server'))
            show('mods',releaseTitle(r),'RF4 '+r.game+' · '+t('服务端')+' '+r.stock, r.date,
              ['API '+r.api,r.clientBytes?t('客户端')+' '+measure(r.clientBytes):'',r.overlayBytes?t('补丁')+' '+measure(r.overlayBytes):''].filter(Boolean).join(' · '),
              options,'','',r.archived?'':'active')
          }
          after=notice('所需组件会在确认后准备。')
        }
        for(const x of s.components.filter(x=>p==='framework'?x.kind!=='server':x.kind!=='framework'))
          show(x.kind==='framework'?'mods':'server',t(x.kind==='framework'?'客户端':x.kind==='server'?'纯净版':'服务端增强'),
            x.version+(x.kind==='server'?'':' · '+(x.revision||'').slice(0,8)),measure(x.bytes),'RF4 '+x.game,host(p,'详情'))
        empty=t('所需组件会在确认后准备。')
      }
      break
    }
    case 'appearance': {
      const names={zh:'简体中文',en:'English',fr:'Français',ru:'Русский',pt:'Português (Brasil)'}
      show('globe',t('语言'),names[s.language],'','',bar(Object.entries(names).map(([k,v])=>btn('language',k,v,'',k===s.language?'chosen':'')).join('')))
      show('spark',t('减少界面动效'),'','', '',btn('motion','',s.reducedMotion?'已开启':'已关闭',s.reducedMotion?'check':'minus'))
      show('palette',t('主题与外观'),s.look,s.themes.length,'',host('appearance','更换主题'),'go','gallery')
      aside=pane(art(0,'large')+`<h3>RF4 Hub · ${E(s.version)}</h3>`+bar(host(p,'偏好设置')))
      break
    }

    case 'gallery':
      tools=host('gallery','主题库','primary')
      search=true
      s.themes.forEach(x=>show('palette',x.name,x.author,x.id===s.design?t('使用中'):x.version,'',
        btn('theme',x.id,'预览','layout'),'theme',x.id,x.id===s.design?'active':''))
      aside=pane(art(0,'large')+`<h3>${E(s.look)}</h3>`+bar(host('appearance','返回内置主题')))
      break
    case 'storage':
      show('disk',t('存储位置'),t('可用空间'),measure(s.available),'',host('storage','更改位置'))
      show('saves',t('全部备份'),t('备份提醒'),s.backups.length,'',host('storage','设置'))
      aside=stat()
      break
    case 'help':
      show('info','RF4 Hub',t('本地单机'),s.version,'',host('help','帮助与关于'))
      show('command',t('快速查找'),'Ctrl + K','',t('搜索环境和页面'),btn('find','','搜索','search'))
      show('palette',t('恢复内置主题'),'Ctrl + Shift + F12','','',host('appearance','主题与外观'))
      aside=pane(notice('右下角 RF4 Hub 可随时打开内置界面。'))
      break
  }
  const searchbox=search?`<label class="search">${ico('search')}<input type="search" value="${E(local.query)}" placeholder="${t('搜索')}" aria-label="${t('搜索')}" id="query"></label>`:''
  const total=rows.length
  const limit=24
  const showList=()=>{
    const q=local.query.trim().toLowerCase()
    const result=rows.filter(x=>!q||[x.name,x.sub,x.tag,x.desc].join(' ').toLowerCase().includes(q))
    local.start=Math.min(local.start,Math.max(0,Math.ceil(result.length/limit)-1)*limit)
    const body=result.slice(local.start,local.start+limit).map((r,i)=>{
      const action=r.on?attrs(r.on,r.key):''
      const open=(inner,css='')=>r.on?`<button ${action} class="recordOpen ${css}">${inner}</button>`:
        `<div class="recordOpen ${css}">${inner}</div>`
      const n=local.start+i
      const parts={open,n,k:pad(n+1),icon:ico(r.icon),name:name(r),sub:`<small>${E(r.sub)}</small>`,
        tag:r.tag!==''?badge(r.tag):'',desc:r.desc?`<p title="${E(r.desc)}">${E(r.desc)}</p>`:'',
        ops:r.ops?`<footer class="ops">${r.ops}</footer>`:'',raw:r}
      return `<article style="--i:${Math.min(i,6)}" class="record ${r.tone}">${app.record(parts,v)}</article>`
    }).join('')
    return body?`<div class="records count-${result.length}">${body}</div>`+(
      result.length>limit?bar((local.start?btn('batch',-limit,'上一页','left'):'')+
      badge((local.start+1)+'–'+Math.min(local.start+limit,result.length)+' / '+result.length)+
      (local.start+limit<result.length?btn('batch',limit,'下一页','right'):'')):''):
      `<div class="empty">${art(2)}<span>${q?t('暂无匹配结果'):E(empty||t('暂无记录'))}</span></div>`
  }

  view.list=showList
  const list=`<div id="collection">${showList()}</div>`
  const meta=caption?`<div class="kicker">${E(caption)}</div>`:''
  const heading=`<div class="title">${meta}<h1 title="${E(titleText)}">${E(titleText)}</h1></div>`
  const ribbon=search||filters?`<div class="ribbon">${searchbox}${filters}</div>`:''
  return {titleText:E(titleText),tools:bar(tools,'tools'),tabs,aside,before,after,ribbon,heading,
    meta,list,total,rows,content:ribbon+before+list+after}
}
function notify(text){
  const toast=document.getElementById('tip')
  toast.textContent=t(text)
  toast.hidden=false
  clearTimeout(timer)
  timer=setTimeout(()=>toast.hidden=true,3200)
}
const go=(p,id='')=>hub.navigate(p,id)
const actions={
  go:p=>go(p), native:p=>hub.native(p,view.w?.id||''), find:()=>finder(), batch:n=>{local.start+=Number(n);render()},
  editor:()=>go('editor'), world:id=>go('world',id), config:id=>go('config',id),
  event:id=>state.worlds.some(x=>x.id===id)?go('diagnose',id):hub.native('history'),
  pick:id=>go(state.page,id),
  step:n=>{
    const {w,worlds}=view
    if(worlds.length) return go(state.page,worlds[(worlds.indexOf(w)+Number(n)+worlds.length)%worlds.length].id)
  },
  new:()=>hub.environment.create(), start:hub.environment.start, stop:hub.environment.stop,
  edit:hub.environment.edit, configure:hub.environment.configure, admin:hub.environment.admin,
  remove:hub.environment.remove, verify:hub.environment.verify, clone:hub.environment.copy,
  refreshBuilds:()=>hub.environment.refreshBuilds(),
  review:()=>{
    if(!draft.name.trim())return notify('请输入环境名称')
    return hub.environment.review(draft)
  },
  edition:key=>{
    if(key==='server'&&!draft.server&&view.w?.locked&&draft.id) return notify('纯净版服务端已锁定')
    disable(key)
    render()
  },
  undo:()=>{draft=initDraft(view.w);render()},
  returnDraft:()=>go(draft.id?'config':'editor'),
  toggle:key=>{
    if(modFor(key)?.server && draft.id && view.w?.locked)return notify('纯净版服务端已锁定')
    choose(key)
    render()
  },
  drop:key=>{disableDependents([modFor(key)?.id]);draft.mods=draft.mods.filter(x=>x.id!==key);render()},
  checkMods:id=>hub.environment.checkMods(id),
  prepareClient:revision=>hub.library.prepare(revision,'client'),
  prepareServer:revision=>hub.library.prepare(revision,'server'),
  linkVersions:key=>{
    draft.separate=key==='split'
    if(!draft.separate){
      const locked=state.builds.find(r=>r.commit===draft.serverRevision&&r.clientAvailable!==false)
      draft.serverRevision=draft.clientRevision=locked?locked.commit:'latest'
    }
    render()
  },
  info:key=>{lastModPage=state.page;chosenMod=modFor(key);return go('detail')},
  listing:id=>{lastModPage='mods';chosenMod=state.community.find(x=>x.id===id);return go('detail')},
  backMod:()=>go(lastModPage||'mods'),
  getMod:hub.mods.get,importMod:()=>hub.mods.import(),refreshMods:()=>hub.mods.refresh(),
  add:()=>hub.library.add(),existing:()=>hub.library.import(),measure:()=>hub.library.measure(),
  backup:hub.saves.create,restore:hub.saves.restore,deleteSave:hub.saves.remove,checkSave:hub.saves.check,
  transfer:target=>hub.saves.transfer(view.w?.id,target),
  theme:hub.preferences.preview,language:hub.preferences.language,motion:()=>hub.preferences.motion(!state.reducedMotion),
  filter:key=>{local.filter=key;local.start=0;render()},
  section:key=>{local.section=key;local.filter='all';local.start=0;render()},
  destination:id=>{local.destination=id;render()}
}
function act(key,value=''){
  const fn=Object.hasOwn(actions,key)?actions[key]:Object.hasOwn(app.actions||{},key)?app.actions[key]:null
  if(!fn)return
  const result=fn(value,view)
  result?.then?.(v=>{
    if(!v.accepted) notify(state.preview?'预览中，请在 Hub 中操作。':'无法处理该请求，请打开内置界面检查。')
  })
}

function finder(){
  const dialog=document.querySelector('#finder')
  dialog.innerHTML=`<div class="cap"><h3>${t('快速查找')}</h3><kbd>Esc</kbd></div>
    <input type="search" placeholder="${t('搜索环境和页面')}" aria-label="${t('快速查找')}"><section></section>`
  const input=dialog.querySelector('input')
  input.oninput=()=>{
    const q=input.value.toLowerCase().trim()
    const items=[...view.worlds.map(x=>[x.name,'world',x.id,'worlds']),
      ...[...navItems,'editor','archive','space','help','transfer','gallery'].map(p=>[title(p),'go',p,glyph(p)])]
    dialog.querySelector('section').innerHTML=items.filter(([n])=>n.toLowerCase().includes(q)).slice(0,50)
      .map(([n,k,x,i])=>tap(k,x,ico(i)+E(n))).join('')||t('暂无匹配结果')
  }
  input.oninput()
  dialog.showModal()
  input.focus()
}
function render(next=state) {
  const prior=state
  const p=next.page
  const change=p!==lastPage
  const selected=previousId!==next.selected
  state=next
  const worlds=state.worlds.filter(x=>!x.archived)
  let w=state.worlds.find(x=>x.id===state.selected)||worlds[0]
  if(w?.archived&&['home','saves','transfer'].includes(p))w=worlds[0]

  const rootEl=document.documentElement
  rootEl.dataset.page=p
  rootEl.dataset.group=group(p)
  if(change) {
    Object.assign(local,{filter:'all',query:'',start:0,focus:0})
    if(!local.section) local.section=state.section
    if(p==='mods' && lastPage!=='detail') local.section=state.section
  }
  const flow=['config','editor','chooser','detail','review']
  const applied=data=>{
    const w=data.worlds.find(x=>x.id===draft.id)
    return JSON.stringify([w?.mods,w?.client,w?.server,w?.clientRevision,w?.serverRevision,w?.service])
  }
  const changedSettings=draft?.id && applied(prior)!==applied(state)
  if(!draft || !flow.includes(lastPage) || changedSettings || selected ||
      p==='editor'&&draft.id || p==='config'&&draft.id!==w?.id) draft=initDraft(p==='editor'?null:w)
  const focused=document.activeElement
  const active=focused?.dataset?.do
  const key=focused?.dataset?.key
  const field=focused?.id
  const caret=focused?.selectionStart
  const scrolls=[...root.querySelectorAll('[data-keep]')].map(el=>[el.scrollTop,el.scrollLeft])
  view={w,s:state,worlds,p,g:group(p),idx:Math.max(0,worlds.indexOf(w)),change,selected,local,
    caption:title(p),count:worlds.length,cover:hub.asset('assets/cover.webp')||hub.asset('assets/cover.svg')}
  const layout=p==='home'?app.home(view):app.inside(view,records(view))
  root.innerHTML=app.shell(view,layout)
  if(change) {
    window.scrollTo(0,0)
    if(!state.reducedMotion) app.enter?.(view,lastPage)
  } else {
    root.querySelectorAll('[data-keep]').forEach((el,i)=>el.scrollTo(scrolls[i]?.[1]||0,scrolls[i]?.[0]||0))
    const el=field?document.getElementById(field):
      [...root.querySelectorAll('[data-do]')].find(el=>el.dataset.do===active && el.dataset.key===key)
    el?.focus({preventScroll:true})
    if(caret!=null && el?.setSelectionRange) el.setSelectionRange(caret,caret)
  }
  app.paint?.(view,lastPage)
  previousId=state.selected
  lastPage=p
}
function mount(design) {
  app=design
  const el=document.documentElement
  const setImage=(key,url)=>{if(url) el.style.setProperty(key,'url("'+url+'")')}
  setImage('--cover',hub.asset('assets/cover.webp')||hub.asset('assets/cover.svg'))
  setImage('--atlas',hub.asset('assets/atlas.webp'))
  document.body.insertAdjacentHTML('beforeend','<dialog id="finder"></dialog><output id="tip" hidden role="status"></output>')
  const dialog=document.querySelector('#finder')
  document.addEventListener('click',event=>{
    const btn=event.target.closest('button[data-do]')
    if(!btn) {
      if(event.target===dialog) dialog.close()
      return
    }
    if(dialog.open) dialog.close()
    const {do:cmd,key}=btn.dataset
    if(!state.reducedMotion) app.press?.(event,btn,view)
    act(cmd,key)
  })
  document.addEventListener('change',e=>{
    const target=e.target
    if(target.dataset.revision && draft){
      const field=target.dataset.revision
      if(field==='pairedRevision') draft.clientRevision=draft.serverRevision=target.value
      else draft[field]=target.value
      if(field==='stock') draft.serverRevision='latest'
      render()
    }
    if(target.dataset.change)act(target.dataset.change,target.value)
  })
  document.addEventListener('input',e=>{
    if(e.target.id==='query'){
      local.query=e.target.value
      local.start=0
      document.querySelector('#collection').innerHTML=view.list()
    }
    if(e.target.id==='draftName') {
      draft.name=e.target.value
      const out=root.querySelector('[data-draft]')
      if(out)out.textContent=draft.name
    }
  })
  document.addEventListener('keydown',e=>{
    if(dialog.open) {
      if(e.key==='Escape'){e.preventDefault();dialog.close();return}
      if(e.key==='Enter' && e.target.tagName==='INPUT') {
        e.preventDefault()
        dialog.querySelector('button')?.click()
      }
      if(['ArrowDown','ArrowUp'].includes(e.key)){
        e.preventDefault()
        const items=[...dialog.querySelectorAll('input,button')]
        items[(items.indexOf(e.target)+items.length+(e.key==='ArrowUp'?-1:1))%items.length].focus()
      }
      return
    }
    if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k') {e.preventDefault();finder();return}
    if(e.target.closest('input,select,textarea')||e.metaKey||e.ctrlKey||e.altKey)return
    if(e.key==='/' && root.querySelector('#query')) {e.preventDefault();root.querySelector('#query').focus();return}
    if(e.key==='Escape' && state.page!=='home') {go('home');return}
    app.key?.(e,view)
  })
  hub.subscribe(render)
  render()
}
return {mount,E,pad,art,ico,name,tap,btn,goto,host,title,t,pager,nav,pages,identity,edition,amount,stateText,
  navItems,glyph,controls,play,setup,stop,measure,when,label,val,compact,space,quick,pick,running,recent,go,act,render,badge,notify}
})()
