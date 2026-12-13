// Offline kit and tour share the same anonymous data as the desktop workshop.
model=themeFixture(catalog,examples)
db=model.db
live={busy:false,conflicts:[]}
const populated=db.worlds
ui.id=populated[0].id
