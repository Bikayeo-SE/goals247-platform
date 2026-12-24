// Creates the application user (runs once, when MongoDB initialises an empty data dir).
// Note: this file runs inside the mongo container through the /docker-entrypoint-initdb.d mechanism.

const adminDb = db.getSiblingDB("admin");

const appUser = process.env.MONGO_APP_USERNAME;
const appPass = process.env.MONGO_APP_PASSWORD;

if (!appUser || !appPass) {
  throw new Error("Missing MONGO_APP_USERNAME or MONGO_APP_PASSWORD");
}

const existing = adminDb.getUser(appUser);
if (existing) {
  print(`User '${appUser}' already exists, skip createUser.`);
} else {
  print(`Creating application user '${appUser}' with readWrite roles...`);
  adminDb.createUser({
    user: appUser,
    pwd: appPass,
    roles: [
      { role: "readWrite", db: "mainapp" },
      { role: "readWrite", db: "streamerPortal" },
    ],
  });
}

// (Optional) create a seed collection so the DB shows up in Compass right away.
// db.getSiblingDB("mainapp").createCollection("init_marker");
// db.getSiblingDB("streamerPortal").createCollection("init_marker");

print("Mongo init user creation done.");
