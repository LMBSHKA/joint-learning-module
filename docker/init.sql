\getenv app_password JOINT_LEARNING_DB_PASSWORD
CREATE ROLE joint_learning LOGIN PASSWORD :'app_password';
ALTER DATABASE joint_learning OWNER TO joint_learning;
